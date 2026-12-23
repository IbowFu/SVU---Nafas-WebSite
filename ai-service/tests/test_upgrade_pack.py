import base64
from unittest.mock import Mock, MagicMock
import numpy as np
import pytest
from ai_modules import detector as d, model_downloader as dl
from ai_modules.fusion import fuse_classifier_and_detector as fuse
from ai_modules.schemas import DetectionBox

IMAGE = np.zeros((160,320,3),np.uint8)
RAW = np.array([[[160,320,160,160,.9],[161,320,160,160,.7],[300,15,10,10,.8],[500,400,40,40,.2]]],np.float32)


def test_letterbox_nms_and_render():
    img,transform = d.letterbox(IMAGE)
    assert img.shape == (640,640,3) and transform == (0,160,640,320)
    assert img[0].min() == 114
    boxes = d.decode(RAW.transpose(0,2,1),transform)
    assert len(boxes) == 1
    box = DetectionBox(**boxes[0])
    assert (box.x,box.y,box.width,box.height) == (.125,.25,.25,.5)
    assert box.confidence == pytest.approx(.9)
    assert base64.b64decode(d.render_localized_image_base64(IMAGE,boxes)).startswith(b'\xff\xd8')
    assert IMAGE.max() == 0


def test_orientation():
    assert d.region(.1,.2) == ('الرئة اليمنى — الجزء العلوي','Right Lung — Upper')
    assert d.region(.9,.9) == ('الرئة اليسرى — الجزء السفلي','Left Lung — Lower')
    assert 'Middle' in d.region(.9,.5)[1]


def test_missing(tmp_path):
    det = d.PneumoniaDetector(tmp_path/'missing')
    assert not det.is_available
    assert fuse(True,IMAGE,det)['status'] == 'detector_unavailable'


@pytest.fixture
def detector(monkeypatch,tmp_path):
    session = Mock()
    session.get_inputs.return_value = [Mock()]
    session.get_inputs.return_value[0].name = 'images'
    session.run.return_value = [RAW.copy()]
    monkeypatch.setattr(d.ort,'InferenceSession',Mock(return_value=session))
    path = tmp_path/'stub'
    path.touch()
    return d.PneumoniaDetector(path)


def test_positive(detector):
    assert fuse(True,IMAGE,detector)['status'] == 'localized'
    assert detector.session.run.call_args.args[1]['images'].shape == (1,3,640,640)
    detector.session.run.return_value[0][:,:,4] = .25
    result = fuse(True,IMAGE,detector)
    assert result['secondary_attempted'] and result['detections']
    detector.session.run.return_value[0][:,:,4] = .1
    result = fuse(True,IMAGE,detector)
    assert result['status'] == 'diffuse_no_box' and result['secondary_attempted']
    detector.session.run.side_effect = RuntimeError()
    assert fuse(True,IMAGE,detector)['status'] == 'detector_unavailable'


@pytest.mark.parametrize('score,review',[(.64,False),(.65,True),(.91,True)])
def test_negative(detector,score,review):
    detector.session.run.return_value[0][:,:,4] = score
    result = fuse(False,IMAGE,detector)
    assert not result['classifier_positive'] and result['status']=='negative'
    assert result['review_required'] == review and not result['detections']


def test_download(tmp_path,monkeypatch):
    for _,key,_ in dl.FILES:
        monkeypatch.delenv(key,raising=False)
    monkeypatch.delenv('NAFAS_FORCE_MODEL_DOWNLOAD',raising=False)
    monkeypatch.setenv('NAFAS_MODEL_META_URL','https://huggingface.co/test')
    monkeypatch.setenv('HF_TOKEN','dummy')
    monkeypatch.setattr(dl.time,'sleep',Mock())
    (tmp_path/'nafas_model.keras').write_bytes(b'local')
    dest = tmp_path/'model_meta.json'
    response = MagicMock(status_code=200,headers={})
    response.__enter__.return_value = response
    response.iter_content.return_value = [b'{',b'}']
    get = Mock(side_effect=[dl.requests.Timeout(),response])
    monkeypatch.setattr(dl.requests,'get',get)
    dl.ensure_models_ready(tmp_path)
    assert get.call_count == 2 and get.call_args.kwargs['headers']['Authorization']=='Bearer dummy'
    assert dest.read_bytes()==b'{}'
    dl.ensure_models_ready(tmp_path)
    assert get.call_count == 2
    monkeypatch.setenv('NAFAS_FORCE_MODEL_DOWNLOAD','true')
    monkeypatch.setenv('NAFAS_MODEL_URL','https://example.org/model')
    response.iter_content.return_value = [b'partial']
    get.side_effect = None
    get.return_value = response
    with pytest.raises(RuntimeError):
        dl.ensure_models_ready(tmp_path)
    assert 'Authorization' not in get.call_args.kwargs['headers']
    assert (tmp_path/'nafas_model.keras').read_bytes()==b'local'
    assert not list(tmp_path.glob('*.tmp'))
