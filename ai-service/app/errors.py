"""One error shape for the whole API:  {"error": {"code", "message"}, "request_id"}.

`code` is a stable, machine-readable string the C# client maps to a localized (AR/EN) message.
`message` is English, for logs and developers only.
"""
from __future__ import annotations


class AppError(Exception):
    def __init__(self, status: int, code: str, message: str):
        super().__init__(message)
        self.status = status
        self.code = code
        self.message = message


# Codes used by the service (kept here as the single source of truth)
UNAUTHORIZED = "unauthorized"                      # 401
EMPTY_FILE = "empty_file"                          # 400
FILE_TOO_LARGE = "file_too_large"                  # 413
UNSUPPORTED_MEDIA_TYPE = "unsupported_media_type"  # 415
INVALID_IMAGE = "invalid_image"                    # 422
IMAGE_TOO_SMALL = "image_too_small"                # 422
IMAGE_DIMENSIONS_TOO_LARGE = "image_dimensions_too_large"  # 422
NOT_GRAYSCALE = "not_grayscale"                    # 422
INVALID_REQUEST = "invalid_request"                # 422
MODEL_UNAVAILABLE = "model_unavailable"            # 503
INFERENCE_FAILED = "inference_failed"              # 500
