#!/usr/bin/env bash
# 얼굴 이미지 준비 -> MakeHuman 모델 생성/얼굴 투영(+안경)/티셔츠 인쇄/텍스처 굽기/내보내기 -> 자세 미리보기
# 사용법: BLENDER=/path/to/blender ./Blender/build_model.sh
set -euo pipefail
cd "$(dirname "$0")/.."
BLENDER="${BLENDER:-blender}"
python3 Blender/tools/make_face_texture.py
for ch in jeong yang pig; do
  "$BLENDER" -b -P Blender/tools/build_monster.py -- --character "$ch" --render
done
"$BLENDER" -b -P Blender/tools/preview_poses.py
"$BLENDER" -b -P Blender/tools/preview_archer.py
