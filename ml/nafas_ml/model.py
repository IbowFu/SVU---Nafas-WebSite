"""Transfer-learning model: DenseNet121 (default) or MobileNetV2 (fallback).

Design notes
- Input is RAW RGB 0-255. Rescaling/Normalization are layers INSIDE the model, so the
  FastAPI service never has to re-implement preprocessing.
- The backbone is built with `input_tensor=` so the graph is FLAT (no nested sub-model).
  That makes Grad-CAM trivial: model.get_layer("conv5_block16_concat") just works.
- Output: one sigmoid unit = P(PNEUMONIA).
"""
from __future__ import annotations

import keras
from keras import layers

BACKBONES = {
    "densenet121": dict(
        cls="DenseNet121",
        preprocess="torch",                    # (x/255 - mean) / std
        cam_layer="conv5_block16_concat",      # last conv feature map (7x7x1024)
        fine_tune_from="conv5_block1_0_bn",    # unfreeze the last dense block
    ),
    "mobilenetv2": dict(
        cls="MobileNetV2",
        preprocess="tf",                       # x/127.5 - 1
        cam_layer="out_relu",
        fine_tune_from="block_13_expand",
    ),
}
HEAD_LAYERS = {"gap", "head_dropout", "pneumonia_prob"}


def build_model(backbone: str = "densenet121", img_size: int = 224, weights: str | None = "imagenet",
                dropout: float = 0.3) -> keras.Model:
    spec = BACKBONES[backbone]
    inp = keras.Input((img_size, img_size, 3), name="image")
    if spec["preprocess"] == "torch":
        x = layers.Rescaling(1 / 255.0, name="rescale")(inp)
        x = layers.Normalization(
            mean=[0.485, 0.456, 0.406], variance=[0.229**2, 0.224**2, 0.225**2], name="imagenet_norm"
        )(x)
    else:
        x = layers.Rescaling(1 / 127.5, offset=-1.0, name="rescale")(inp)

    base = getattr(keras.applications, spec["cls"])(include_top=False, weights=weights, input_tensor=x)
    x = layers.GlobalAveragePooling2D(name="gap")(base.output)
    x = layers.Dropout(dropout, name="head_dropout")(x)
    out = layers.Dense(1, activation="sigmoid", dtype="float32", name="pneumonia_prob")(x)
    return keras.Model(inp, out, name=f"nafas_{backbone}")


def compile_model(model: keras.Model, lr: float) -> None:
    model.compile(
        optimizer=keras.optimizers.Adam(lr),
        loss="binary_crossentropy",
        metrics=[
            keras.metrics.BinaryAccuracy(name="accuracy"),
            keras.metrics.AUC(name="auc"),
            keras.metrics.Recall(name="recall"),
            keras.metrics.Precision(name="precision"),
        ],
    )


def freeze_backbone(model: keras.Model) -> None:
    """Stage 1: train only the new head."""
    for l in model.layers:
        l.trainable = l.name in HEAD_LAYERS


def unfreeze_for_finetune(model: keras.Model, backbone: str) -> None:
    """Stage 2: unfreeze the last block. BatchNorm stays frozen (stable with small batches)."""
    start = model.layers.index(model.get_layer(BACKBONES[backbone]["fine_tune_from"]))
    for i, l in enumerate(model.layers):
        l.trainable = (i >= start or l.name in HEAD_LAYERS) and not isinstance(l, layers.BatchNormalization)
