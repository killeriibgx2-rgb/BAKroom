#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Клиент управления Computer Use для агента Arena (работает из песочницы).

Примеры:
  python3 relay_ctl.py status
  python3 relay_ctl.py info
  python3 relay_ctl.py screen --out /tmp/pc.png
  python3 relay_ctl.py screen --window "Unity"
  python3 relay_ctl.py video --seconds 6 --fps 10 --out /tmp/pc.zip
  python3 relay_ctl.py windows
  python3 relay_ctl.py windows --match "Unity"
  python3 relay_ctl.py focus --match "Unity"
  python3 relay_ctl.py launch --program "notepad.exe"
  python3 relay_ctl.py input move --x 1280 --y 720
  python3 relay_ctl.py input click --button left --count 2
  python3 relay_ctl.py input key --key enter
  python3 relay_ctl.py input type --text "hello"
  python3 relay_ctl.py input scroll --delta -3
  python3 relay_ctl.py exec "git status --short" --timeout 30
  python3 relay_ctl.py read Assets/Scripts/Core/QualityTier.cs
  python3 relay_ctl.py write Assets/Test.txt --text "test"
  python3 relay_ctl.py list Assets
  python3 relay_ctl.py processes
  python3 relay_ctl.py kill Unity
  python3 relay_ctl.py clipboard --text "copy"
  python3 relay_ctl.py notify --message "Ready"

URL и токен: env BAKROOM_RELAY_URL / BAKROOM_RELAY_TOKEN или --url/--token.
"""

import argparse
import base64
import json
import os
import sys
import time
import urllib.error
import urllib.request

URL = os.environ.get("BAKROOM_RELAY_URL", "").rstrip("/")
TOKEN = os.environ.get("BAKROOM_RELAY_TOKEN", "")


def req(path, payload=None, method=None, timeout=60):
    if not URL:
        raise RuntimeError("Не задан BAKROOM_RELAY_URL / --url")
    if not TOKEN:
        raise RuntimeError("Не задан BAKROOM_RELAY_TOKEN / --token")
    data = json.dumps(payload).encode("utf-8") if payload is not None else None
    r = urllib.request.Request(
        URL + path,
        data=data,
        method=method or ("POST" if data is not None else "GET"),
        headers={"X-BAKroom-Token": TOKEN, "Content-Type": "application/json"},
    )
    with urllib.request.urlopen(r, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8"))


def send(ctype, args, wait=300, poll=0.5, priority=False):
    out = req("/control/command", {"type": ctype, "args": args, "agent_id": "*", "priority": priority})
    cid = out["cmd_id"]
    deadline = time.time() + wait
    while time.time() < deadline:
        res = req("/control/result?cmd_id=" + cid)
        if res.get("ready"):
            return res["result"]
        time.sleep(poll)
    return {"ok": False, "error": "control wait timeout", "cmd_id": cid}


def save_binary(path, data_b64):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, "wb") as f:
        f.write(base64.b64decode(data_b64))
    return os.path.getsize(path)


def main():
    global URL, TOKEN
    ap = argparse.ArgumentParser(description="BAKroom Computer Use client")
    ap.add_argument("--url", default=None)
    ap.add_argument("--token", default=None)
    sub = ap.add_subparsers(dest="cmd", required=True)

    sub.add_parser("status")
    sub.add_parser("info")
    sub.add_parser("ping")

    p = sub.add_parser("screen", help="скриншот")
    p.add_argument("--out", default="/tmp/bakroom_screen.png")
    p.add_argument("--window", default=None, help="напр. Unity")

    p = sub.add_parser("video", help="видео-захват")
    p.add_argument("--seconds", type=int, default=6)
    p.add_argument("--fps", type=int, default=10)
    p.add_argument("--width", type=int, default=960)
    p.add_argument("--height", type=int, default=540)
    p.add_argument("--out", default="/tmp/bakroom_video.zip")

    p = sub.add_parser("windows", help="окна")
    p.add_argument("--match", default=None)

    p = sub.add_parser("focus", help="фокус окна")
    p.add_argument("--match", required=True)

    sub.add_parser("activate_desktop")

    p = sub.add_parser("launch", help="запуск программы")
    p.add_argument("--program", required=True)
    p.add_argument("--arguments", default="")
    p.add_argument("--working-dir", default="")

    p = sub.add_parser("kill", help="завершение процесса")
    p.add_argument("--target", required=True)

    sub.add_parser("processes", help="процессы")

    p = sub.add_parser("input", help="ввод мышь/клавиатура")
    p.add_argument("action", choices=["move", "click", "drag", "key", "type", "scroll"])
    p.add_argument("--x", type=int, default=0)
    p.add_argument("--y", type=int, default=0)
    p.add_argument("--relative", action="store_true")
    p.add_argument("--steps", type=int, default=1)
    p.add_argument("--button", default="left")
    p.add_argument("--count", type=int, default=1)
    p.add_argument("--key", default=None)
    p.add_argument("--text", default=None)
    p.add_argument("--delta", type=int, default=-3)
    p.add_argument("--duration-ms", type=int, default=400)

    p = sub.add_parser("exec", help="выполнение команды")
    p.add_argument("command")
    p.add_argument("--timeout", type=int, default=120)

    p = sub.add_parser("read", help="чтение файла")
    p.add_argument("path")

    p = sub.add_parser("write", help="запись файла")
    p.add_argument("path")
    p.add_argument("--file", default=None, help="локальный файл с содержимым")
    p.add_argument("--text", default=None)

    p = sub.add_parser("list", help="содержимое папки")
    p.add_argument("path")

    p = sub.add_parser("clipboard", help="буфер обмена")
    p.add_argument("--text", default=None)

    p = sub.add_parser("notify", help="сообщение на ПК")
    p.add_argument("--message", required=True)

    a = ap.parse_args()
    if a.url:
        URL = a.url.rstrip("/")
    if a.token:
        TOKEN = a.token

    if a.cmd == "status":
        print(json.dumps(req("/status"), ensure_ascii=False, indent=2))
        return 0

    if a.cmd == "info":
        res = send("info", {}, wait=60)
    elif a.cmd == "ping":
        res = send("ping", {}, wait=30)
    elif a.cmd == "screen":
        res = send("screenshot", {"window": a.window}, wait=180, priority=True)
        if res.get("ok") and res.get("image_base64"):
            sz = save_binary(a.out, res["image_base64"])
            res = {k: v for k, v in res.items() if k != "image_base64"}
            res["saved_to"] = a.out
            res["bytes"] = sz
    elif a.cmd == "video":
        res = send("video", {
            "seconds": a.seconds, "fps": a.fps,
            "width": a.width, "height": a.height,
        }, wait=max(300, a.seconds * 20 + 120))
        if res.get("ok") and res.get("zip_base64"):
            sz = save_binary(a.out, res["zip_base64"])
            res = {k: v for k, v in res.items() if k != "zip_base64"}
            res["saved_to"] = a.out
            res["zip_bytes"] = sz
    elif a.cmd == "windows":
        res = send("windows", {"match": a.match}, wait=60)
    elif a.cmd == "focus":
        res = send("focus", {"match": a.match}, wait=60)
    elif a.cmd == "activate_desktop":
        res = send("activate_desktop", {"match": None}, wait=60)
    elif a.cmd == "launch":
        res = send("launch", {"program": a.program, "arguments": a.arguments, "working_dir": a.working_dir}, wait=60)
    elif a.cmd == "kill":
        res = send("kill", {"target": a.target}, wait=60)
    elif a.cmd == "processes":
        res = send("processes", {}, wait=60)
    elif a.cmd == "input":
        if a.action == "move":
            res = send("input", {"action": "mouse_move", "x": a.x, "y": a.y, "relative": a.relative, "steps": a.steps}, wait=30)
        elif a.action == "click":
            res = send("input", {"action": "mouse_click", "button": a.button, "count": a.count}, wait=60)
        elif a.action == "drag":
            res = send("input", {"action": "mouse_drag", "x": a.x, "y": a.y, "duration_ms": a.duration_ms}, wait=60)
        elif a.action == "key":
            res = send("input", {"action": "key_press", "key": a.key, "count": a.count}, wait=60)
        elif a.action == "type":
            res = send("input", {"action": "key_type", "text": a.text or ""}, wait=60)
        elif a.action == "scroll":
            res = send("input", {"action": "scroll", "delta": a.delta, "x": a.x, "y": a.y}, wait=30)
    elif a.cmd == "exec":
        res = send("exec", {"command": a.command, "timeout": a.timeout}, wait=a.timeout + 30)
    elif a.cmd == "read":
        res = send("read", {"path": a.path}, wait=60)
    elif a.cmd == "write":
        if a.file is not None:
            with open(a.file, "r", encoding="utf-8") as f:
                content = f.read()
        else:
            content = a.text or ""
        res = send("write", {"path": a.path, "content": content}, wait=60)
    elif a.cmd == "list":
        res = send("list", {"path": a.path}, wait=60)
    elif a.cmd == "clipboard":
        res = send("clipboard", {"text": a.text}, wait=30)
    elif a.cmd == "notify":
        res = send("notify", {"message": a.message}, wait=30)
    else:
        return 1

    print(json.dumps(res, ensure_ascii=False, indent=2))
    return 0 if res.get("ok") else 1


if __name__ == "__main__":
    try:
        sys.exit(main())
    except urllib.error.HTTPError as e:
        print("HTTP %d: %s" % (e.code, e.read().decode("utf-8", "replace")), file=sys.stderr)
        sys.exit(1)
    except Exception as e:
        print("ERROR: %s" % e, file=sys.stderr)
        sys.exit(1)
