"""Upload validation + decoding.

Order matters (cheap checks first, never trust the client):
  1. stream the body with a hard byte cap          -> 413
  2. identify the REAL format from the bytes       -> 415   (extension / Content-Type are ignored)
  3. check dimensions from the header only         -> 422   (before decoding, to stop decompression bombs)
  4. decode with OpenCV                            -> 422
  5. heuristic: X-rays are grayscale               -> 422   (configurable)
"""
from __future__ import annotations

import io

import cv2
import numpy as np
from fastapi import UploadFile
from PIL import Image, UnidentifiedImageError

from . import errors as E
from .errors import AppError
from .settings import Settings

ALLOWED_FORMATS = {"JPEG", "PNG"}
_CHUNK = 256 * 1024


async def read_limited(upload: UploadFile, max_bytes: int) -> bytes:
    buf = bytearray()
    while chunk := await upload.read(_CHUNK):
        buf.extend(chunk)
        if len(buf) > max_bytes:
            raise AppError(413, E.FILE_TOO_LARGE, f"File exceeds the {max_bytes // (1024 * 1024)} MB limit.")
    if not buf:
        raise AppError(400, E.EMPTY_FILE, "The uploaded file is empty.")
    return bytes(buf)


def decode_xray(data: bytes, s: Settings) -> np.ndarray:
    """Validate and decode to an RGB uint8 array at ORIGINAL resolution."""
    try:
        with Image.open(io.BytesIO(data)) as im:
            fmt, (w, h) = im.format, im.size
    except (UnidentifiedImageError, OSError, SyntaxError, ValueError, Image.DecompressionBombError):
        raise AppError(415, E.UNSUPPORTED_MEDIA_TYPE, "Not a readable JPEG or PNG image.") from None

    if fmt not in ALLOWED_FORMATS:
        raise AppError(415, E.UNSUPPORTED_MEDIA_TYPE, f"Format {fmt} is not supported; use JPEG or PNG.")
    if min(w, h) < s.min_side_px:
        raise AppError(422, E.IMAGE_TOO_SMALL, f"Image is {w}x{h}px; the shorter side must be >= {s.min_side_px}px.")
    if max(w, h) > s.max_side_px or w * h > s.max_pixels:
        raise AppError(422, E.IMAGE_DIMENSIONS_TOO_LARGE, f"Image is {w}x{h}px, above the allowed maximum.")

    bgr = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
    if bgr is None:
        raise AppError(422, E.INVALID_IMAGE, "The image is corrupted or truncated.")
    rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)

    if s.grayscale_check:
        f = rgb[::8, ::8].astype(np.int16)
        diff = (np.abs(f[..., 0] - f[..., 1]).mean() + np.abs(f[..., 1] - f[..., 2]).mean()) / 2
        if diff > s.grayscale_tolerance:
            raise AppError(422, E.NOT_GRAYSCALE, "The image is in colour; a chest X-ray is expected.")
    return rgb
