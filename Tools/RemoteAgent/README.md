# BAKroom Remote Agent

Мост между твоим Windows-ПК и агентом Arena — **полный Computer Use**.
Ты запускаешь один скрипт на ПК, он сам выходит наружу к реле в песочнице,
и агент может:

- снимать **экран и окна** (скриншоты, видео-захват);
- **управлять мышью и клавиатурой** — клики, перетаскивание, нажатия,
  набор текста, колесо прокрутки;
- **запускать любые программы**, скрывать/фокусировать окна,
  просматривать и завершать процессы;
- читать и записывать **файлы** (в пределах папки проекта),
  читать буфер обмена, выдавать сообщения на экран;
- увидеть железо (GPU, драйвер, CPU, RAM, Unity) и запускать Unity в batchmode.

**Никаких зависимостей на ПК:** PowerShell 5.1 + .NET из Windows 10/11.
Скрипт не ставит ничего в автозагрузку, не требует прав администратора,
не трогает реестр. Остановка — `Ctrl+C`.

## Как запустить

1. Агент в песочнице поднимает реле и выдаёт ссылку вида
   `https://8765-XXXXXX.e2b.app` и токен (32 hex-символов). Токен сохраняется
   в `Tools/RemoteAgent/.relay_token` — после перезапуска песочницы он не меняется,
   подключение не ломается.
2. На ПК создать конфигурационный файл `C:\tools\bakroom-agent.config.json`:

```json
{
  "Relay": "https://8765-XXXXXX.e2b.app",
  "Token": "ТОКЕН",
  "ProjectRoot": "C:\\путь\\к\\BAKroom"
}
```

3. Запустить агент:

```powershell
powershell -ExecutionPolicy Bypass -File C:\tools\bakroom-agent.ps1
```

   или передать параметры вручную:

```powershell
powershell -ExecutionPolicy Bypass -File C:\tools\bakroom-agent.ps1 `
  -Relay "https://8765-XXXXXX.e2b.app" `
  -Token "ТОКЕН" `
  -ProjectRoot "C:\путь\к\BAKroom"
```

4. В окне появится `Подключено к реле... Computer Use готов.`

## Что делать при смене песочницы

Песочница может перезапуститься, и адрес реле изменится. **Агент не нужно
перезапускать** — просто отредактирует `C:\tools\bakroom-agent.config.json`:

```powershell
@"
{
  "Relay": "https://НОВЫЙ-ПОРТ-НОВЫЙ.e2b.app",
  "Token": "НОВЫЙ-ТОКЕН",
  "ProjectRoot": "C:\\Users\\Полина\\Desktop\\BAKroom-main"
}
"@ | Set-Content C:\tools\bakroom-agent.config.json -Encoding UTF8
```

Агент автоматически перечитает конфиг при каждой попытке подключения и сам
подключится к новому адресу без перезапуска.

## Командный набор

| Команда | Что делает |
| --- | --- |
| `status` / `ping` | статус агента |
| `info` | железо, GPU, драйвер, Unity, папка |
| `screenshot [--window X]` | скриншот экрана или окна |
| `video --seconds N --fps N` | видео-захват, возвращает ZIP кадров |
| `windows [--match X]` | список окна (заголовок, PID, размер) |
| `focus --match X` | вывести окно на передний план |
| `activate_desktop` | скрыть все окна (рабочий стол) |
| `launch --program X [--arguments Y]` | запустить программу |
| `input move/click/drag/key/type/scroll` | мышь и клавиатура |
| `processes` / `kill --target X` | список/завершение процессов |
| `exec "cmd" --timeout N` | выполнение команды (cmd.exe) |
| `read PATH` / `write PATH` / `list PATH` | файлы в ProjectRoot |
| `clipboard --text X` | буфер обмена |
| `notify --message X` | пуш-сообщение на экран |

Примеры из песочницы:

```bash
python3 Tools/RemoteAgent/relay_ctl.py status
python3 Tools/RemoteAgent/relay_ctl.py info
python3 Tools/RemoteAgent/relay_ctl.py screen --out /tmp/pc.png --window "Unity"
python3 Tools/RemoteAgent/relay_ctl.py input key --key enter
python3 Tools/RemoteAgent/relay_ctl.py launch --program "notepad.exe"
python3 Tools/RemoteAgent/relay_ctl.py exec "git status --short" --timeout 30
```

## Безопасность

- Каждый запрос проверяется по токену (`X-BAKroom-Token`).
- Все пути чтения/записи проверяются: выход за пределы `ProjectRoot` запрещён.
- Деструктивные команды (`Remove-Item -Recurse`, `rmdir /s`, `del /f /s`,
  `format`, `diskpart`, `shutdown`, `reg delete`) отклоняются.
- Токен живёт в памяти реле и в `.relay_token`; не коммитится в git.
- Реле работает без авторизации на `/` (статусная страница), остальное — токены.

## Файлы

| Файл | Где работает | Назначение |
| --- | --- | --- |
| `bakroom-agent.ps1` | твой ПК | Computer Use-агент |
| `relay_server.py` | песочница | HTTP-реле (Python 3 stdlib) |
| `relay_ctl.py` | песочница | CLI управления агентом |

Лог агента на ПК: `%TEMP%\bakroom-agent.log`.
