import argparse
import os
from pathlib import Path
from huggingface_hub import HfApi, hf_hub_url

FILES = {'NAFAS_MODEL_URL':'nafas_model.keras', 'NAFAS_MODEL_META_URL':'model_meta.json',
         'NAFAS_DETECTOR_URL':'nafas_detector.onnx', 'NAFAS_DETECTOR_META_URL':'detector_meta.json'}


def publish(folder):
    repo = os.environ['HF_REPO_ID']
    api = HfApi(token=os.environ['HF_TOKEN'])
    for name in FILES.values():
        path = folder/name
        if not path.is_file() or not path.stat().st_size:
            raise FileNotFoundError(path)
    api.create_repo(repo_id=repo, private=True, exist_ok=True)
    commit = api.upload_folder(repo_id=repo, folder_path=str(folder), allow_patterns=list(FILES.values()))
    for key, name in FILES.items():
        print(key + '=' + hf_hub_url(repo, name, revision=commit.oid))


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('folder', type=Path, nargs='?', default=Path('artifacts'))
    publish(parser.parse_args().folder)
