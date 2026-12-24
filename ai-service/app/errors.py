from __future__ import annotations


class AppError(Exception):
    def __init__(self, status: int, code: str, message: str):
        super().__init__(message)
        self.status = status
        self.code = code
        self.message = message


UNAUTHORIZED = "unauthorized"
EMPTY_FILE = "empty_file"
FILE_TOO_LARGE = "file_too_large"
UNSUPPORTED_MEDIA_TYPE = "unsupported_media_type"
INVALID_IMAGE = "invalid_image"
IMAGE_TOO_SMALL = "image_too_small"
IMAGE_DIMENSIONS_TOO_LARGE = "image_dimensions_too_large"
NOT_GRAYSCALE = "not_grayscale"
INVALID_REQUEST = "invalid_request"
MODEL_UNAVAILABLE = "model_unavailable"
INFERENCE_FAILED = "inference_failed"
