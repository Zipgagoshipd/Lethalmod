"""
사진에서 MediaPipe 얼굴 그물(478점)과 머리 자세를 뽑아 JSON 으로 저장한다.
결과 JSON 은 저장소(Blender/source/)에 보관하므로 사진을 바꿀 때만 다시 실행하면 된다.

  pip install mediapipe opencv-python-headless
  curl -L -o face_landmarker.task \
    https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task
  python3 Blender/tools/detect_face_mesh.py Blender/source/yang_face.jpg Blender/source/yang_face_mediapipe.json \
    --model face_landmarker.task

(Linux 에서 libEGL 오류가 나면: apt-get install libegl1 libgles2)

저장 형식: {"size": [W, H], "pts": [[x 픽셀, y 픽셀, z(깊이, x 와 같은 배율)] * 478], "pose": 4x4 (표준 얼굴 -> 카메라)}
"""
import argparse
import json

import mediapipe as mp
from mediapipe.tasks import python as mpp
from mediapipe.tasks.python import vision


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("photo")
    ap.add_argument("out")
    ap.add_argument("--model", default="face_landmarker.task")
    a = ap.parse_args()
    opts = vision.FaceLandmarkerOptions(base_options=mpp.BaseOptions(model_asset_path=a.model),
                                        output_facial_transformation_matrixes=True, num_faces=1)
    det = vision.FaceLandmarker.create_from_options(opts)
    img = mp.Image.create_from_file(a.photo)
    res = det.detect(img)
    if not res.face_landmarks:
        raise SystemExit("no face found")
    w, h = img.width, img.height
    pts = [[p.x * w, p.y * h, p.z * w] for p in res.face_landmarks[0]]
    pose = [list(map(float, row)) for row in res.facial_transformation_matrixes[0]]
    with open(a.out, "w") as f:
        json.dump({"size": [w, h], "pts": pts, "pose": pose}, f)
    print(f"{len(pts)} landmarks -> {a.out}")


if __name__ == "__main__":
    main()
