"""Local (no Colab, no GPU, no Ultralytics) tests for the detector data pipeline and the deployment contracts."""
import sys
from pathlib import Path

ML_DIR = Path(__file__).resolve().parents[1]
if str(ML_DIR) not in sys.path:
    sys.path.insert(0, str(ML_DIR))
