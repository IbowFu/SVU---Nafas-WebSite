"""HTTPS-only model bootstrap. Atomicity is per file, not per release."""
import json
import logging
import os
from pathlib import Path
import tempfile
import time
import zipfile
from urllib.parse import urlparse
import requests

FILES = [('nafas_model.keras','NAFAS_MODEL_URL',True), ('model_meta.json','NAFAS_MODEL_META_URL',True),
         ('nafas_detector.onnx','NAFAS_DETECTOR_URL',False), ('detector_meta.json','NAFAS_DETECTOR_META_URL',False)]


def _download(url, dest):
    parsed = urlparse(url)
    if parsed.scheme != 'https' or not parsed.hostname or parsed.username:
        raise ValueError('Use trusted HTTPS URLs')
    headers = {'Accept-Encoding':'identity'}
    token = os.getenv('HF_TOKEN')
    if token and parsed.hostname == 'huggingface.co' and parsed.port in (None,443):
        headers['Authorization'] = 'Bearer ' + token
    for attempt in range(3):
        tmp = None
        try:
            with requests.get(url, headers=headers, stream=True, timeout=(10,120)) as res:
                res.raise_for_status()
                if res.status_code != 200 or 'text/html' in res.headers.get('Content-Type',''):
                    raise ValueError('Unexpected response')
                with tempfile.NamedTemporaryFile(dir=dest.parent, suffix='.tmp', delete=False) as fp:
                    tmp = Path(fp.name)
                    for chunk in res.iter_content(1024*1024):
                        fp.write(chunk)
                    fp.flush()
                    os.fsync(fp.fileno())
                size = tmp.stat().st_size
                if not size or size != int(res.headers.get('Content-Length',size)):
                    raise ValueError('Incomplete response')
            if dest.suffix == '.json' and not isinstance(json.loads(tmp.read_bytes()),dict):
                raise ValueError('Expected metadata object')
            if dest.suffix == '.keras' and not zipfile.is_zipfile(tmp):
                raise ValueError('Expected Keras 3 archive')
            os.replace(tmp,dest)
            return
        except (OSError,ValueError,requests.RequestException):
            if attempt == 2:
                raise RuntimeError(f'Could not fetch {dest.name}') from None
            time.sleep(2**attempt)
        finally:
            if tmp:
                tmp.unlink(missing_ok=True)


def ensure_models_ready(model_dir):
    folder = Path(model_dir)
    folder.mkdir(parents=True, exist_ok=True)
    force = os.getenv('NAFAS_FORCE_MODEL_DOWNLOAD','').strip().lower() == 'true'
    ready = {}
    for name,key,required in FILES:
        dest = folder/name
        url = os.getenv(key)
        if force or not (dest.is_file() and dest.stat().st_size):
            if not url:
                if required:
                    raise RuntimeError(f'Missing {key}')
                if not dest.is_file() or not dest.stat().st_size:
                    continue
            else:
                try:
                    _download(url,dest)
                except (RuntimeError, ValueError, OSError):
                    if required:
                        raise
                    logging.warning('Optional artifact unavailable: %s',name)
                    continue
        ready[name] = dest
    return ready
