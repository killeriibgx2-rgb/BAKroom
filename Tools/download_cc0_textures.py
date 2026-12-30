#!/usr/bin/env python3
"""
BAKroom: скачивание CC0-текстур ambientCG в проект.

Зачем: текстуры Level 0 не рисуются кодом и не берутся со стоковых превью —
это настоящие PBR-наборы ambientCG (CC0, можно в коммерцию без атрибуции):
  Carpet011          -- жёлтый ворсистый ковёр (пол)
  Wallpaper001A      -- обои под покраску (стены, тонируются в жёлтый материалом)
  OfficeCeiling001   -- офисные плиты 60x60 (потолок)

В репозитории лежат 1K-версии (чтобы проект сразу запускался).
Этот скрипт скачивает 4K-JPG.zip с ambientCG и кладёт
*_4K-JPG_Color.jpg / *_4K-JPG_NormalGL.jpg рядом в
Assets/Resources/Textures/Surfaces/. Код материалов ищет сначала 4K,
потом 2K, потом 1K — ничего править не нужно, Unity сам переимпортирует.

Использование (из корня репозитория):
  python Tools/download_cc0_textures.py             # все три набора в 4K
  python Tools/download_cc0_textures.py --resolution 8K
  python Tools/download_cc0_textures.py --asset Carpet011
  python Tools/download_cc0_textures.py --dry-run   # только показать URL и размеры

Размеры 4K-JPG.zip на ambientCG: ~100-140 МБ на набор. Скачивание идёт напрямую
с ambientCG, нужен интернет на машине пользователя.
"""
import argparse
import io
import sys
import urllib.request
import zipfile
from pathlib import Path

ASSETS = ["Carpet011", "Wallpaper001A", "OfficeCeiling001"]
KEEP_SUFFIXES = ("_Color.jpg", "_NormalGL.jpg")
DEST = Path(__file__).resolve().parent.parent / "Assets" / "Resources" / "Textures" / "Surfaces"


def download_url(asset: str, resolution: str) -> str:
    return f"https://ambientcg.com/get?file={asset}_{resolution}-JPG.zip"


def head_size(url: str) -> str:
    try:
        req = urllib.request.Request(url, method="HEAD", headers={"User-Agent": "Mozilla/5.0 (BAKroom texture fetcher)"})
        with urllib.request.urlopen(req, timeout=30) as resp:
            size = resp.headers.get("Content-Length")
            return f"{int(size) / 1e6:.0f} MB" if size else "размер неизвестен"
    except Exception as exc:  # noqa: BLE001 - скрипт для пользователя, печатаем честно
        return f"HEAD не удался ({exc})"


def fetch_zip(url: str) -> bytes:
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 (BAKroom texture fetcher)"})
    with urllib.request.urlopen(req, timeout=600) as resp:
        return resp.read()


def main() -> int:
    parser = argparse.ArgumentParser(description="Скачать CC0-текстуры ambientCG (4K) в Assets/Resources/Textures/Surfaces")
    parser.add_argument("--resolution", choices=["2K", "4K", "8K"], default="4K")
    parser.add_argument("--asset", action="append", choices=ASSETS, help="только этот набор (можно несколько раз)")
    parser.add_argument("--dry-run", action="store_true", help="только показать URL и размеры, ничего не качать")
    args = parser.parse_args()

    assets = args.asset or ASSETS
    DEST.mkdir(parents=True, exist_ok=True)

    for asset in assets:
        url = download_url(asset, args.resolution)
        print(f"{asset}: {url}")
        if args.dry_run:
            print(f"  размер: {head_size(url)}")
            continue

        print("  качаю...")
        data = fetch_zip(url)
        print(f"  скачано {len(data) / 1e6:.0f} MB, распаковываю Color + NormalGL...")
        with zipfile.ZipFile(io.BytesIO(data)) as zf:
            extracted = 0
            for name in zf.namelist():
                if not name.endswith(KEEP_SUFFIXES):
                    continue
                target = (DEST / Path(name).name).resolve()
                if DEST.resolve() not in target.parents:  # защита от zip-slip
                    print(f"  пропуск подозрительного пути: {name}")
                    continue
                target.write_bytes(zf.read(name))
                print(f"  -> {target.name} ({target.stat().st_size / 1e6:.1f} MB)")
                extracted += 1
        if extracted == 0:
            print(f"  ВНИМАНИЕ: в архиве {asset} не нашлось файлов {KEEP_SUFFIXES}", file=sys.stderr)

    if not args.dry_run:
        print("\nГотово. Вернись в Unity — текстуры переимпортируются сами, "
              "материалы подхватят 4K автоматически (поиск 4K -> 2K -> 1K).")
        print("Источники и лицензия CC0: см. Docs/Textures-Licenses.md")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
