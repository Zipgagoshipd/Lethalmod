"""
얼굴 사진의 특징점 478개를 MediaPipe FaceLandmarker 로 찾아 저장한다 (개발용, 사진을 바꿨을 때만 다시 실행).

  python3 Blender/tools/detect_landmarks.py <face_landmarker.task> chichi_front.jpg chichi_right.jpg ...

  - 사진은 Blender/source/ 에서 찾고, 결과는 Blender/source/landmarks/<사진 이름>.json 으로 저장
    {"size": [W, H], "pts": [[x, y, z], ...] (픽셀, z 는 깊이로 x 와 같은 단위, 카메라 쪽이 -),
     "pose": 4x4, "yaw"/"pitch"/"roll" (도, pitch + = 고개 숙임)}
  - make_face_texture.py 가 이 파일로 눈/코/입/턱 특징점과 얼굴 윤곽을 계산하고,
    build_monster.py 가 옆/위 사진의 카메라 위치를 맞출 때 쓴다. (빌드에는 MediaPipe 가 필요 없음)
  - 모델 파일: https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task
  - 필요 패키지: pip install mediapipe opencv-python-headless numpy
"""
import json
import os
import sys

import cv2
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "source")
OUT = os.path.join(SRC, "landmarks")


def main():
    import mediapipe as mp
    from mediapipe.tasks import python as mpp
    from mediapipe.tasks.python import vision

    model, names = sys.argv[1], sys.argv[2:]
    opts = vision.FaceLandmarkerOptions(base_options=mpp.BaseOptions(model_asset_path=model),
                                        output_facial_transformation_matrixes=True, num_faces=2)
    det = vision.FaceLandmarker.create_from_options(opts)
    os.makedirs(OUT, exist_ok=True)
    for name in names:
        im = cv2.imread(os.path.join(SRC, name), cv2.IMREAD_UNCHANGED)
        if im is None:
            raise SystemExit(f"cannot read {name}")
        if im.ndim == 3 and im.shape[2] == 4:          # 투명 배경 -> 흰색
            a = im[..., 3:4].astype(np.float32) / 255
            im = (im[..., :3] * a + 255 * (1 - a)).astype(np.uint8)
        H, W = im.shape[:2]
        rgb = np.ascontiguousarray(cv2.cvtColor(im, cv2.COLOR_BGR2RGB))
        res = det.detect(mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb))
        if not res.face_landmarks:
            raise SystemExit(f"no face found in {name}")
        # 가장 큰 얼굴 (뒤에 다른 사람이 찍힌 사진도 있음)
        i = max(range(len(res.face_landmarks)),
                key=lambda k: np.ptp([p.x for p in res.face_landmarks[k]]))
        pts = [[p.x * W, p.y * H, p.z * W] for p in res.face_landmarks[i]]
        M = np.array(res.facial_transformation_matrixes[i])
        R = M[:3, :3]
        info = {
            "size": [W, H],
            "pts": [[round(v, 2) for v in p] for p in pts],
            "pose": M.round(6).tolist(),
            "yaw": round(float(np.degrees(np.arctan2(R[0, 2], R[2, 2]))), 2),
            "pitch": round(float(np.degrees(np.arcsin(-R[1, 2]))), 2),
            "roll": round(float(np.degrees(np.arctan2(R[1, 0], R[0, 0]))), 2),
        }
        stem = os.path.splitext(name)[0]
        with open(os.path.join(OUT, stem + ".json"), "w") as f:
            json.dump(info, f, separators=(",", ":"))
        print(f"{name}: yaw {info['yaw']} pitch {info['pitch']} roll {info['roll']}")
    det.close()


if __name__ == "__main__":
    main()
