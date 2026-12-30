#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
BAKroom Remote Agent — реле для полного управления ПК (Computer Use).

Стандартная библиотека Python 3, слушает 0.0.0.0, пробрасывается наружу как
live-preview (https://<port>-<sandbox>.e2b.app).

Схема (обратное подключение, NAT не мешает):
  [ПК пользователя]  --выходит наружу-->  [этот реле]  <--подключаюсь--  [агент Arena]
  bakroom-agent.ps1                      HTTP JSON                     relay_ctl.py

Токен берётся из BAKROOM_RELAY_TOKEN, иначе из файла .relay_token рядом с этим
скриптом (не коммитится), иначе генерируется и сохраняется туда же. Благодаря
этому перезапуск песочницы не ломает подключение: токен остаётся прежним.
"""

import argparse
import json
import os
import secrets
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

HERE = os.path.dirname(os.path.abspath(__file__))
TOKEN_FILE = os.path.join(HERE, ".relay_token")


def load_token():
    env = os.environ.get("BAKROOM_RELAY_TOKEN")
    if env:
        return env
    try:
        with open(TOKEN_FILE, "r", encoding="utf-8") as f:
            tok = f.read().strip()
            if tok:
                return tok
    except OSError:
        pass
    tok = secrets.token_hex(16)
    try:
        with open(TOKEN_FILE, "w", encoding="utf-8") as f:
            f.write(tok)
    except OSError:
        pass
    return tok


TOKEN = load_token()
MAX_BODY = 64 * 1024 * 1024  # серия кадров / большие скриншоты
MAX_HISTORY = 200
COMMAND_TTL = 1800

LOCK = threading.Lock()
STATE = {
    "agents": {},   # agent_id -> {"last_seen": float, "info": dict}
    "commands": {},  # cmd_id -> dict
    "order": [],    # cmd_id в порядке создания
}


def now():
    return time.time()


def prune():
    t = now()
    for aid, rec in list(STATE["agents"].items()):
        if t - rec["last_seen"] > 600:
            del STATE["agents"][aid]
    for cid in list(STATE["order"]):
        cmd = STATE["commands"].get(cid)
        if cmd and t - cmd["created"] > COMMAND_TTL and cmd["status"] not in ("done", "timeout", "cancelled"):
            cmd["status"] = "timeout"
    STATE["order"] = STATE["order"][-MAX_HISTORY:]


def public_state():
    t = now()
    prune()
    return {
        "agents": [
            {"id": aid, "last_seen": round(t - rec["last_seen"], 1), "info": rec["info"]}
            for aid, rec in STATE["agents"].items()
        ],
        "recent": [
            {
                "id": cid,
                "agent_id": STATE["commands"][cid]["agent_id"],
                "type": STATE["commands"][cid]["type"],
                "status": STATE["commands"][cid]["status"],
                "created": round(t - STATE["commands"][cid]["created"], 1),
            }
            for cid in STATE["order"]
            if cid in STATE["commands"]
        ],
    }


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, fmt, *args):
        print("[%s] %s" % (self.address_string(), fmt % args), flush=True)

    def _send(self, code, obj, content_type="application/json; charset=utf-8"):
        body = obj if isinstance(obj, bytes) else json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        try:
            self.wfile.write(body)
        except (BrokenPipeError, ConnectionResetError):
            pass

    def _authorized(self, qs):
        supplied = self.headers.get("X-BAKroom-Token") or (qs.get("token") or [None])[0]
        return supplied == TOKEN

    def _body(self):
        length = int(self.headers.get("Content-Length") or "0")
        if length <= 0:
            return {}
        if length > MAX_BODY:
            raise ValueError("body too large")
        return json.loads(self.rfile.read(length).decode("utf-8"))

    def do_GET(self):
        u = urlparse(self.path)
        qs = parse_qs(u.query)
        path = u.path.rstrip("/") or "/"

        if path == "/":
            html = """<!doctype html><html lang="ru"><head><meta charset="utf-8">
<title>BAKroom Computer Use</title><style>
body{font:15px/1.5 system-ui,sans-serif;background:#1b1a16;color:#e8e2c8;padding:28px;max-width:900px}
h1{color:#f2d879}pre{background:#25241e;padding:14px;border-radius:8px;overflow:auto}
</style></head><body><h1>BAKroom Computer Use — реле</h1>
<p>Агент на ПК подключён, если в статусе есть <b>agents</b>. Команды и токен выдаются в чате.</p>
<pre id="s">загрузка...</pre>
<script>setInterval(()=>fetch('/status').then(r=>r.json()).then(d=>{
document.getElementById('s').textContent=JSON.stringify(d,null,2);}),2000);</script>
</body></html>"""
            self._send(200, html.encode("utf-8"), "text/html; charset=utf-8")
            return

        if not self._authorized(qs):
            self._send(401, {"error": "unauthorized"})
            return

        if path in ("/health", "/status"):
            self._send(200, {"ok": True, "ts": now(), **public_state()})
            return

        if path == "/agent/poll":
            aid = (qs.get("agent_id") or [""])[0]
            with LOCK:
                self._touch(aid)
                candidates = [
                    STATE["commands"][cid]
                    for cid in STATE["order"]
                    if cid in STATE["commands"]
                    and STATE["commands"][cid]["agent_id"] in (aid, "*")
                    and STATE["commands"][cid]["status"] == "queued"
                ]
                if candidates:
                    # Сначала высокий приоритет, затем FIFO
                    candidates.sort(key=lambda c: (-c["priority"], c["created"]))
                    cmd = candidates[0]
                    cmd["status"] = "sent"
                    cmd["sent_at"] = now()
                    self._send(200, {"cmd": {"id": cmd["id"], "type": cmd["type"], "args": cmd["args"]}})
                    return
            self._send(200, {"cmd": None})
            return

        if path == "/control/result":
            cid = (qs.get("cmd_id") or [""])[0]
            with LOCK:
                cmd = STATE["commands"].get(cid)
                if not cmd:
                    self._send(404, {"error": "unknown cmd_id"})
                    return
                if cmd["status"] == "done":
                    self._send(200, {"ready": True, "status": "done", "result": cmd["result"]})
                elif cmd["status"] in ("timeout", "cancelled"):
                    self._send(200, {"ready": True, "status": cmd["status"],
                                     "result": {"ok": False, "error": cmd["status"]}})
                else:
                    self._send(200, {"ready": False, "status": cmd["status"]})
            return

        self._send(404, {"error": "not found"})

    def do_POST(self):
        u = urlparse(self.path)
        qs = parse_qs(u.query)
        path = u.path.rstrip("/") or "/"

        if not self._authorized(qs):
            self._send(401, {"error": "unauthorized"})
            return

        try:
            data = self._body()
        except (ValueError, UnicodeDecodeError) as exc:
            self._send(400, {"error": str(exc)})
            return

        if path == "/agent/hello":
            aid = str(data.get("agent_id") or "pc")
            with LOCK:
                STATE["agents"][aid] = {"last_seen": now(), "info": data.get("info", {})}
            print("AGENT CONNECTED:", aid, flush=True)
            self._send(200, {"ok": True, "agent_id": aid, "server_time": now()})
            return

        if path == "/agent/result":
            cid = str(data.get("cmd_id") or "")
            with LOCK:
                cmd = STATE["commands"].get(cid)
                if not cmd:
                    self._send(404, {"error": "unknown cmd_id"})
                    return
                cmd["status"] = "done"
                cmd["result"] = data.get("result", {})
            self._send(200, {"ok": True})
            return

        if path == "/control/command":
            allowed = {
                "ping", "info", "screenshot", "video", "windows", "focus",
                "activate_desktop", "launch", "input", "exec", "read", "write",
                "list", "processes", "kill", "clipboard", "notify",
            }
            ctype = data.get("type")
            if ctype not in allowed:
                self._send(400, {"error": "unknown command type"})
                return
            aid = str(data.get("agent_id") or "*")
            with LOCK:
                if aid != "*" and aid not in STATE["agents"]:
                    self._send(409, {"error": "agent not connected", "agents": list(STATE["agents"])})
                    return
                cid = secrets.token_hex(6)
                STATE["commands"][cid] = {
                    "id": cid,
                    "agent_id": aid,
                    "type": ctype,
                    "args": data.get("args") or {},
                    "priority": 1 if data.get("priority") else 0,
                    "created": now(),
                    "status": "queued",
                    "result": None,
                }
                STATE["order"].append(cid)
                prune()
            self._send(200, {"ok": True, "cmd_id": cid})
            return

        if path == "/control/cancel":
            cid = str(data.get("cmd_id") or "")
            with LOCK:
                cmd = STATE["commands"].get(cid)
                if not cmd:
                    self._send(404, {"error": "unknown cmd_id"})
                    return
                if cmd["status"] == "done":
                    self._send(409, {"error": "already done"})
                    return
                cmd["status"] = "cancelled"
            self._send(200, {"ok": True})
            return

        self._send(404, {"error": "not found"})

    @staticmethod
    def _touch(aid):
        if aid in STATE["agents"]:
            STATE["agents"][aid]["last_seen"] = now()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=int(os.environ.get("BAKROOM_RELAY_PORT", "8765")))
    ap.add_argument("--host", default="0.0.0.0")
    args = ap.parse_args()
    print("=" * 72, flush=True)
    print("BAKroom Computer Use relay on http://%s:%d" % (args.host, args.port), flush=True)
    print("TOKEN=%s" % TOKEN, flush=True)
    print("=" * 72, flush=True)
    srv = ThreadingHTTPServer((args.host, args.port), Handler)
    srv.daemon_threads = True
    try:
        srv.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        srv.server_close()


if __name__ == "__main__":
    main()
