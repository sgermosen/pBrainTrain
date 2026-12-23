#!/usr/bin/env python3
"""Localiza un Chromium y lo usa sin ventana (headless) para convertir HTML/SVG en PNG.

Lo usan generate_image_questions.py y generate_spotdiff.py. Orden de búsqueda:
  1. Variable de entorno CHROMIUM_PATH con la ruta al ejecutable. Si está definida y no sirve,
     se informa el error en vez de buscar otro navegador.
  2. El Chromium que instala Playwright (python -m playwright install chromium, o con npx):
     PLAYWRIGHT_BROWSERS_PATH o la caché por usuario de cada sistema, la revisión más nueva primero.
  3. Chrome, Chromium o Edge instalados en el sistema (Windows, macOS y Linux).

Diagnóstico:  python tools/chromium_render.py   (o python3; en Windows también py)
  Muestra el navegador elegido y hace una captura de prueba en un directorio temporal.
  Con --solo-detectar no hace la captura (así no necesita Pillow).
"""
import functools
import glob
import importlib.util
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import time
from typing import Iterator, List, NamedTuple

ENV_VAR = "CHROMIUM_PATH"

# Chromium recorta ~90 px del alto del viewport en --screenshot: se captura con margen extra y
# se recorta al tamaño exacto con Pillow.
EXTRA_HEIGHT = 160

# Ejecutable dentro de cada carpeta chromium-<revisión> de Playwright, según el sistema y la
# versión de Playwright (chrome-win64, chrome-linux, chrome-mac-arm64/...app, etc.).
_PLAYWRIGHT_EXECUTABLES = (
    ("chrome-*", "chrome.exe"),
    ("chrome-*", "chrome"),
    ("chrome-*", "*.app", "Contents", "MacOS", "*"),
)


class Browser(NamedTuple):
    path: str
    source: str  # "CHROMIUM_PATH", "Playwright" o "sistema"


class ChromiumNotFoundError(RuntimeError):
    """No hay un Chromium utilizable; el mensaje explica cómo instalar o indicar uno."""


def _is_executable(path: str) -> bool:
    return bool(path) and os.path.isfile(path) and os.access(path, os.X_OK)


def _playwright_roots() -> List[str]:
    """Carpetas donde Playwright guarda sus navegadores, con la misma prioridad que Playwright."""
    roots = []
    custom = os.environ.get("PLAYWRIGHT_BROWSERS_PATH", "").strip()
    if custom and custom != "0":
        roots.append(os.path.expanduser(custom))
    else:
        home = os.path.expanduser("~")
        if sys.platform == "win32":
            cache = os.environ.get("LOCALAPPDATA") or os.path.join(home, "AppData", "Local")
        elif sys.platform == "darwin":
            cache = os.path.join(home, "Library", "Caches")
        else:
            cache = os.environ.get("XDG_CACHE_HOME") or os.path.join(home, ".cache")
        roots.append(os.path.join(cache, "ms-playwright"))
    # Con PLAYWRIGHT_BROWSERS_PATH=0 los navegadores quedan dentro del paquete de Python.
    try:
        spec = importlib.util.find_spec("playwright")
    except (ImportError, ValueError):
        spec = None
    package_dirs = list(spec.submodule_search_locations or []) if spec else []
    for package_dir in package_dirs:
        roots.append(os.path.join(package_dir, "driver", "package", ".local-browsers"))
    # Contenedor Linux donde se generaron los assets originales.
    roots.append("/ms-playwright")
    return roots


def _revision(folder: str) -> int:
    return int(os.path.basename(folder).rsplit("-", 1)[1])


def _playwright_candidates() -> Iterator[str]:
    for root in _playwright_roots():
        yield os.path.join(root, "chromium")  # enlace directo, como en /ms-playwright
        folders = [f for f in glob.glob(os.path.join(glob.escape(root), "chromium-*"))
                   if re.fullmatch(r"chromium-\d+", os.path.basename(f))]
        for folder in sorted(folders, key=_revision, reverse=True):
            for pattern in _PLAYWRIGHT_EXECUTABLES:
                yield from sorted(glob.glob(os.path.join(glob.escape(folder), *pattern)))


def _system_candidates() -> Iterator[str]:
    if sys.platform == "win32":
        bases = [os.environ.get(v) for v in ("ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA")]
        for relative in (("Google", "Chrome", "Application", "chrome.exe"),
                         ("Chromium", "Application", "chrome.exe"),
                         ("Microsoft", "Edge", "Application", "msedge.exe")):
            for base in bases:
                if base:
                    yield os.path.join(base, *relative)
        names = ("chrome", "chromium", "msedge")
    elif sys.platform == "darwin":
        for app in ("Google Chrome.app/Contents/MacOS/Google Chrome",
                    "Chromium.app/Contents/MacOS/Chromium",
                    "Microsoft Edge.app/Contents/MacOS/Microsoft Edge"):
            for base in ("/Applications", os.path.expanduser("~/Applications")):
                yield os.path.join(base, app)
        names = ("google-chrome", "chromium", "microsoft-edge")
    else:
        names = ("chromium", "chromium-browser", "google-chrome", "google-chrome-stable",
                 "microsoft-edge", "microsoft-edge-stable")
        yield from ("/snap/bin/chromium", "/opt/google/chrome/chrome", "/opt/microsoft/msedge/msedge")
    for name in names:
        found = shutil.which(name)
        if found:
            yield found


@functools.lru_cache(maxsize=None)
def find_chromium() -> Browser:
    """Devuelve el Chromium a usar o lanza ChromiumNotFoundError con instrucciones."""
    custom = os.environ.get(ENV_VAR, "").strip().strip('"')
    if custom:
        path = os.path.abspath(os.path.expanduser(custom))
        if _is_executable(path):
            return Browser(path, ENV_VAR)
        raise ChromiumNotFoundError(
            f'{ENV_VAR} apunta a "{custom}", que no es un ejecutable. Corrige la ruta o quita la '
            "variable para buscar Chromium automáticamente.")
    for path in _playwright_candidates():
        if _is_executable(path):
            return Browser(path, "Playwright")
    for path in _system_candidates():
        if _is_executable(path):
            return Browser(path, "sistema")
    raise ChromiumNotFoundError(
        "No se encontró Chromium, Chrome ni Edge. Opciones:\n"
        f"  - Indicar el ejecutable con la variable {ENV_VAR}\n"
        f"      bash:        export {ENV_VAR}=/ruta/a/chrome\n"
        f"      PowerShell:  $env:{ENV_VAR} = 'C:\\ruta\\a\\chrome.exe'\n"
        "  - Instalar el Chromium de Playwright:\n"
        "      python -m pip install playwright\n"
        "      python -m playwright install chromium\n"
        "  - Instalar Google Chrome, Chromium o Microsoft Edge.\n"
        f"Carpetas de Playwright revisadas: {', '.join(_playwright_roots())}")


def _remove_tree(path: str) -> None:
    """Borra un temporal; en Windows Chromium puede tardar un instante en soltar sus archivos."""
    for _ in range(10):
        shutil.rmtree(path, ignore_errors=True)
        if not os.path.exists(path):
            return
        time.sleep(0.3)
    print(f"Aviso: no se pudo borrar el temporal {path}", file=sys.stderr)


def screenshot_html(html: str, out_png: str, width: int, height: int, timeout: float = 120) -> None:
    """Renderiza `html` con Chromium headless y guarda en `out_png` un PNG RGB de width x height."""
    try:
        from PIL import Image
    except ImportError:
        sys.exit("Falta Pillow: python -m pip install -r tools/requirements.txt")
    browser = find_chromium()
    workdir = tempfile.mkdtemp(prefix="braintrain-render-")
    try:
        page = os.path.join(workdir, "page.html")
        shot = os.path.join(workdir, "shot.png")
        with open(page, "w", encoding="utf-8", newline="\n") as f:
            f.write(html)
        # Sin --user-data-dir a propósito: el modo headless ya usa un perfil temporal propio (no choca
        # con un Chrome/Edge abierto) y, con un perfil explícito, el Chromium de Playwright en Windows
        # se queda colgado sin escribir la captura.
        command = [browser.path, "--headless=new", "--no-sandbox", "--hide-scrollbars",
                   f"--screenshot={shot}", f"--window-size={width},{height + EXTRA_HEIGHT}",
                   pathlib.Path(page).as_uri()]
        try:
            result = subprocess.run(command, capture_output=True, encoding="utf-8",
                                    errors="replace", timeout=timeout)
        except subprocess.TimeoutExpired:
            raise RuntimeError(f"{browser.path} no terminó la captura en {timeout:.0f} s.") from None
        if result.returncode != 0 or not os.path.isfile(shot):
            detail = (result.stderr or result.stdout or "").strip()[-1500:]
            raise RuntimeError(
                f"{browser.path} no generó la captura (código {result.returncode}).\n{detail}")
        with Image.open(shot) as image:
            image.crop((0, 0, width, height)).convert("RGB").save(out_png, optimize=True)
    finally:
        _remove_tree(workdir)


def _self_test() -> bool:
    """Captura un rectángulo de color conocido y comprueba tamaño y color del resultado."""
    color = (0x6C, 0x4D, 0xF4)
    html = ('<!DOCTYPE html><html><head><meta charset="utf-8"><style>*{margin:0}</style></head>'
            '<body><svg width="64" height="48" xmlns="http://www.w3.org/2000/svg">'
            '<rect width="64" height="48" fill="#6C4DF4"/></svg></body></html>')
    out_dir = tempfile.mkdtemp(prefix="braintrain-render-prueba-")
    try:
        out = os.path.join(out_dir, "prueba.png")
        screenshot_html(html, out, 64, 48)  # si falta Pillow, sale aquí con el aviso de instalación
        from PIL import Image
        with Image.open(out) as image:
            size, pixel = image.size, image.getpixel((32, 24))
    finally:
        _remove_tree(out_dir)
    ok = size == (64, 48) and all(abs(a - b) <= 3 for a, b in zip(pixel, color))
    print(f"Captura de prueba: {size[0]}x{size[1]}, color central {pixel}: {'OK' if ok else 'INESPERADO'}")
    return ok


if __name__ == "__main__":
    try:
        found = find_chromium()
    except ChromiumNotFoundError as error:
        sys.exit(str(error))
    print(f"Chromium ({found.source}): {found.path}")
    if "--solo-detectar" not in sys.argv[1:]:
        sys.exit(0 if _self_test() else 1)
