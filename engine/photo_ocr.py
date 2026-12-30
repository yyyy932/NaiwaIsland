"""One PNG via stdin, one UTF-8 JSON response. The worker never needs a network."""
import json
from pathlib import Path
import re
import sys

LIB = Path(__file__).resolve().parent / "ocr_lib"
sys.path.insert(0, str(LIB))


def offline(event, args):
    if event in ("socket.connect", "socket.getaddrinfo", "socket.sendto"):
        raise PermissionError("Local OCR only")


sys.addaudithook(offline)
import cv2
import numpy as np
from rapidocr import RapidOCR


def detector():
    models = LIB / "rapidocr" / "models"
    options = {
        "Det.model_path": str(models / "PP-OCRv6_det_small.onnx"),
        "Cls.model_path": str(models / "ch_ppocr_mobile_v2.0_cls_mobile.onnx"),
        "Rec.model_path": str(models / "PP-OCRv6_rec_small.onnx"),
        "EngineConfig.onnxruntime.intra_op_num_threads": 3,
        "EngineConfig.onnxruntime.inter_op_num_threads": 1,
        "Global.log_level": "error",
        "Global.max_side_len": 2080,
        "Global.text_score": 0.55,
        "Det.limit_type": "max",
        "Det.limit_side_len": 2080,
    }
    for key, path in options.items():
        if key.endswith("model_path") and not Path(path).is_file():
            raise FileNotFoundError(path)
    cv2.setNumThreads(2)
    return RapidOCR(params=options)


def prepare(image, enhance):
    h, w = image.shape[:2]
    longest = max(h, w)
    # Keep small or tightly cropped lines legible without ballooning a 4K crop.
    if enhance:
        scale = min(3.2, 2016 / longest, max(1.55, 1200 / longest))
    else:
        scale = min(2.5, 1600 / longest, max(1.2, 850 / longest))
    resized = cv2.resize(image, None, fx=scale, fy=scale,
                         interpolation=cv2.INTER_AREA if scale < 1 else cv2.INTER_CUBIC)
    if enhance:
        gray = cv2.cvtColor(resized, cv2.COLOR_BGR2GRAY)
        gray = cv2.createCLAHE(clipLimit=2.5, tileGridSize=(8, 8)).apply(gray)
        sharp = cv2.addWeighted(gray, 1.55, cv2.GaussianBlur(gray, (0, 0), 1.1), -0.55, 0)
        resized = cv2.cvtColor(sharp, cv2.COLOR_GRAY2BGR)
    return cv2.copyMakeBorder(resized, 16, 16, 16, 16, cv2.BORDER_REPLICATE)


def read(engine, image, enhance):
    result = engine(prepare(image, enhance), box_thresh=0.42 if enhance else 0.5)
    if not result.txts:
        return [], 0.0
    lines = []
    for box, text, score in zip(result.boxes, result.txts, result.scores):
        text = text.strip()
        if not text or (len(text) == 1 and score < 0.75):
            continue
        x, y = box.mean(axis=0)
        height = max(1, np.linalg.norm(box[0] - box[3]))
        lines.append((y, x, height, text, float(score)))
    count = sum(len(line[3]) for line in lines)
    quality = sum(len(t) * s for _, _, _, t, s in lines) / max(1, count)
    return lines, quality


def layout(lines):
    # Use character height instead of a fixed pixel tolerance for same-row boxes.
    rows = []
    for line in sorted(lines):
        y, x, height, text, score = line
        if not rows or y - rows[-1][0][0] > 0.46 * min(height, rows[-1][0][2]):
            rows.append([])
        rows[-1].append(line)
    output = []
    for i, row in enumerate(rows):
        value = " ".join(item[3] for item in sorted(row, key=lambda a: a[1]))
        prev = rows[i-1] if i else []
        # Reconnect wrapped English sentences so translation sees the full phrase.
        if (len(prev) == len(row) == 1 and re.match("[a-z]", value)
                and re.search(r"[A-Za-z,]$", output[-1])
                and row[0][0] - prev[0][0] < 1.7 * max(prev[0][2], row[0][2])
                and abs(row[0][1] - prev[0][1]) < 6 * max(prev[0][2], row[0][2])):
            output[-1] += " " + value
        else:
            output.append(value)
    return "\n".join(output)


def recognize(image, enhanced):
    engine = detector()
    lines, score = read(engine, image, enhanced)
    if not enhanced and score < 0.88:
        other, quality = read(engine, image, True)
        if quality > score and len(other) >= 0.7 * len(lines):
            lines, score, enhanced = other, quality, True
    return {"Text": layout(lines), "Enhanced": enhanced,
            "Uncertain": any(line[4] < 0.85 for line in lines)}


if __name__ == "__main__":
    # .NET Framework's redirected StreamWriter may prepend a UTF-8 BOM.
    data = sys.stdin.buffer.read().removeprefix(b"\xef\xbb\xbf")
    pixels = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
    if pixels is None:
        raise ValueError("No image")
    reply = recognize(pixels, "--enhance" in sys.argv)
    sys.stdout.buffer.write(json.dumps(reply, ensure_ascii=False).encode("utf-8"))
