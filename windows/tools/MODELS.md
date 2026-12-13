# 抠图、人脸模型从哪来（W4）

模型文件很大，不放进仓库，放在 `文档\Tufty-models\`。全在本机跑，不联网。

| 文件 | 来源 | 授权 |
|---|---|---|
| `modnet/model.onnx`（26 MB） | https://huggingface.co/Xenova/modnet （`onnx/model.onnx`），原作 https://github.com/ZHKKKe/MODNet | Apache 2.0 |
| `birefnet-lite/model.onnx`（224 MB） | https://huggingface.co/onnx-community/BiRefNet_lite-ONNX （`onnx/model.onnx`），原作 https://huggingface.co/ZhengPeng7/BiRefNet_lite | MIT |
| `mediapipe-face/face_detector.onnx`、`face_landmarks_detector.onnx` | Google `face_landmarker.task`（https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task）里的两个 .tflite，用 `tools/tfl2onnx.py` 转 | Apache 2.0（正式发布前再核对原文） |
| `mediapipe-face/face_landmark.onnx`（备用，468 点） | https://storage.googleapis.com/mediapipe-assets/face_landmark.tflite，同样用 `tfl2onnx.py` 转 | Apache 2.0 |

转换：`python -I tools/tfl2onnx.py <输入.tflite> <输出.onnx>`（要 `pip install tflite onnx numpy`）。
2026-12-14 核对过：找脸模型用这个脚本和 tflite2onnx 各转一次，同一张随机图输出完全一样。
