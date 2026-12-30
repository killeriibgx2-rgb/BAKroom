#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Клиент управления для агента Arena (работает из песочницы).

Примеры:
  python3 relay_ctl.py --url https://8765-XXXX.e2b.app --token TOK status
  python3 relay_ctl.py ... info
  python3 relay_ctl.py ... screenshot --out /tmp/pc.png
  python3 relay_ctl.py ... exec "git status --short" --timeout 30
  python3 relay_ctl.py ... read Assets/Scripts/Core/QualityTier.cs
  python3 relay_ctl.py ... write Assets/.../foo.txt --file ./foo.txt
  python3 relay_ctl.py ... unity_batch BAKroom.Core.CaptureScreenshots --timeout 600

URL и токен можно задать через env BAKROOM_RELAY_URL / BAKROOM_RELAY_TOKEN.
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


def req(path, payload=None, method=None, timeout=40):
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


def send(ctype, args, wait=300, poll=0.6):
    out = req("/control/command", {"type": ctype, "args": args, "agent_id": "*"})
    cid = out["cmd_id"]
    deadline = time.time() + wait
    while time.time() < deadline:
        res = req("/control/result?cmd_id=" + cid)
        if res.get("ready"):
            return res["result"]
        time.sleep(poll)
    return {"ok": False, "error": "control wait timeout", "cmd_id": cid}


def main():
    global URL, TOKEN
    ap = argparse.ArgumentParser()
    ap.add_argument("--url", default=None)
    ap.add_argument("--token", default=None)
    sub = ap.add_subparsers(dest="cmd", required=True)

    sub.add_parser("status")
    sub.add_parser("info")
    sub.add_parser("ping")

    p = sub.add_parser("screenshot")
    p.add_argument("--out", default="/tmp/bakroom_screen.png")
    p.add_argument("--window", default=None, help="например unity — снять окно редактора")

    p = sub.add_parser("exec")
    p.add_argument("command")
    p.add_argument("--timeout", type=int, default=120)

    p = sub.add_parser("read")
    p.add_argument("path")

    p = sub.add_parser("write")
    p.add_argument("path")
    p.add_argument("--file", default=None, help="локальный файл с содержимым")
    p.add_argument("--text", default=None)

    p = sub.add_parser("unity_batch")
    p.add_argument("method", help="например BAKroom.Core.CaptureScreenshots.Run")
    p.add_argument("--timeout", type=int, default=600)

    a = ap.parse_args()
    if a.url:
        URL = a.url.rstrip("/")
    if a.token:
        TOKEN = a.token

    if a.cmd == "status":
        print(json.dumps(req("/status"), ensure_ascii=False, indent=2))
        return 0

    if a.cmd == "info":
        res = send("info", {}, wait=30)
    elif a.cmd == "ping":
        res = send("ping", {}, wait=30)
    elif a.cmd == "screenshot":
        res = send("screenshot", {"window": a.window}, wait=180)
        if res.get("ok") and res.get("image_base64"):
            with open(a.out, "wb") as f:
                f.write(base64.b64decode(res["image_base64"]))
            res = {k: v for k, v in res.items() if k != "image_base64"}
            res["saved_to"] = a.out
            res["bytes"] = os.path.getsize(a.out)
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
    elif a.cmd == "unity_batch":
        res = send("unity_batch", {"method": a.method, "timeout": a.timeout}, wait=a.timeout + 60)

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
