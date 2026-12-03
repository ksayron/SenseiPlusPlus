"""Prepare pinned, local-only demo inference assets. No service accounts or paid APIs."""
import argparse
import concurrent.futures
import hashlib
import json
import pathlib
import re
import time
import urllib.request
import urllib.parse
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
ASSETS = [
    ("llama.zip", "https://github.com/ggml-org/llama.cpp/releases/download/b12835/llama-b12835-bin-win-cpu-x64.zip", "be1493ce6ea53672105edf5a821ea2dc7c812a8e596e1aa31347313699afb3e7"),
    ("whisper.zip", "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip", "ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b"),
    ("models/Qwen3-4B-Q4_K_M.gguf", "https://huggingface.co/Qwen/Qwen3-4B-GGUF/resolve/main/Qwen3-4B-Q4_K_M.gguf", "7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5"),
    ("models/ggml-base.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin", None),
]
for language, voice in [("en_US", "lessac"), ("ru_RU", "ruslan")]:
    base = f"https://huggingface.co/rhasspy/piper-voices/resolve/main/{language[:2]}/{language}/{voice}/medium/"
    for extension in [".onnx", ".onnx.json"]:
        name = language + "-" + voice + "-medium" + extension
        ASSETS.append(("voices/" + name, base + name, None))
    ASSETS.append((f"voices/{language}-{voice}-MODEL_CARD", base + "MODEL_CARD", None))

def metadata(item):
    """Get publisher size/hash before trusting an existing or downloaded file."""
    name, url, expected = item
    parts = urllib.parse.urlparse(url).path.strip('/').split('/')
    if 'github.com/' in url:
        endpoint = f"https://api.github.com/repos/{'/'.join(parts[:2])}/releases/tags/{parts[4]}"
        with urllib.request.urlopen(endpoint, timeout=30) as response:
            release = json.load(response)
        asset = next(a for a in release['assets'] if a['name'] == parts[-1])
        expected = expected or (asset.get('digest') or '').removeprefix('sha256:') or None
        return name, url, expected, asset['size']
    repository = '/'.join(parts[:2]); filename = '/'.join(parts[4:]); folder = filename.rpartition('/')[0]
    endpoint = f"https://huggingface.co/api/models/{repository}/tree/{parts[3]}" + ('/' + folder if folder else '')
    with urllib.request.urlopen(endpoint, timeout=30) as response:
        files = json.load(response)
    asset = next(a for a in files if a['path'] == filename)
    expected = expected or asset.get('lfs', {}).get('oid')
    if name.endswith(('.bin', '.gguf', '.onnx')) and not expected:
        raise RuntimeError(f'Publisher checksum missing: {name}')
    return name, url, expected, asset['size']

def checksum(path):
    with path.open('rb') as source:
        return hashlib.file_digest(source, 'sha256').hexdigest()

def download(root, item):
    name, url, expected, total = item
    target = root / name
    target.parent.mkdir(parents=True, exist_ok=True)
    if target.exists():
        if target.stat().st_size == total and (not expected or checksum(target) == expected):
            return name, target.stat().st_size
    partial = target.with_suffix(target.suffix + ".partial")
    if target.exists():
        if target.stat().st_size < total and not partial.exists():
            target.replace(partial)  # Recover a previous truncated download, never trust its extension.
        else:
            raise RuntimeError(f"Existing {name} failed verification. Move it aside, then retry.")
    if partial.exists() and partial.stat().st_size >= total:
        if partial.stat().st_size == total and (not expected or checksum(partial) == expected):
            partial.replace(target)
            return name, total
        raise RuntimeError(f"Existing partial {name} failed verification. Move it aside, then retry.")
    for attempt in range(3):
        try:
            while (start := partial.stat().st_size if partial.exists() else 0) < total:
                end = min(start + 8 * 1024 * 1024, total) - 1
                request = urllib.request.Request(url, headers={"User-Agent": "SenseiInterviewPreparation/1", "Range": f"bytes={start}-{end}"})
                with urllib.request.urlopen(request, timeout=60) as response:
                    if start and (response.status != 206 or not response.headers.get('Content-Range', '').startswith(f'bytes {start}-')):
                        raise RuntimeError(f'Server ignored resume range for {name}; no data was appended.')
                    received = 0
                    with partial.open('ab') as output:
                        while received < end - start + 1:
                            chunk = response.read(min(64 * 1024, end - start + 1 - received))
                            if not chunk:
                                break
                            output.write(chunk); received += len(chunk)
                    if not received:
                        raise OSError(f'Empty response for {name}')
                print(f'{name}: {partial.stat().st_size * 100 // total}% ({partial.stat().st_size // 1048576}/{total // 1048576} MiB)', flush=True)
            if partial.stat().st_size != total or expected and checksum(partial) != expected:
                raise RuntimeError(f"Downloaded checksum mismatch: {name}")
            partial.replace(target)
            print(f"Prepared {name} ({target.stat().st_size // 1024 // 1024} MiB)", flush=True)
            return name, target.stat().st_size
        except (OSError, TimeoutError) as error:
            if attempt == 2:
                raise
            print(f"Retrying {name}: {type(error).__name__}", flush=True)
            time.sleep(2)

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--directory", type=pathlib.Path, default=ROOT / ".local" / "interviews")
    parser.add_argument('--profile', choices=['cpu', 'gpu'], default='cpu')
    parser.add_argument('--speech-model', choices=['base', 'small'], default='base')
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=True)
    assets = list(ASSETS)
    if args.speech_model == 'small':
        assets[3] = ('models/ggml-small.bin', 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin', None)
    if args.profile == 'gpu':
        with urllib.request.urlopen('https://api.github.com/repos/ggml-org/llama.cpp/releases/tags/b12835', timeout=30) as response:
            release = json.load(response)
        candidates = [a for a in release['assets'] if 'bin-win-cuda-' in a['name'] and 'x64' in a['name'] and 'cudart' not in a['name']]
        if not candidates:
            raise RuntimeError('No pinned Windows CUDA runtime found. Use CPU or supply a verified local CUDA build.')
        selected = max(candidates, key=lambda a: tuple(map(int, re.search(r'win-cuda-(\d+)\.(\d+)', a['name']).groups())))
        cuda_version = re.search(r'win-cuda-(\d+\.\d+)-x64', selected['name']).group(1)
        assets[0] = ('llama-gpu.zip', selected['browser_download_url'], (selected.get('digest') or '').removeprefix('sha256:') or None)
        for a in release['assets']:
            if 'cudart' in a['name'] and f'win-cuda-{cuda_version}-x64' in a['name']:
                assets.append(('cuda/' + a['name'], a['browser_download_url'], (a.get('digest') or '').removeprefix('sha256:') or None))
        assets[2] = ('models/Qwen3-8B-Q4_K_M.gguf', 'https://huggingface.co/Qwen/Qwen3-8B-GGUF/resolve/main/Qwen3-8B-Q4_K_M.gguf', None)
    verified = [metadata(item) for item in assets]
    (args.directory / ('download-plan-' + args.profile + '.json')).write_text(json.dumps(verified, indent=2), encoding='utf-8')
    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda item: download(args.directory, item), verified))
    for name in ["llama", "whisper"]:
        destination = args.directory / (('llama-' + args.profile) if name == 'llama' else name)
        destination.mkdir(exist_ok=True)
        archive_path = args.directory / ('llama-gpu.zip' if name == 'llama' and args.profile == 'gpu' else name + '.zip')
        with zipfile.ZipFile(archive_path) as archive:
            for info in archive.infolist():
                resolved = (destination / info.filename).resolve()
                if not resolved.is_relative_to(destination.resolve()):
                    raise RuntimeError("Archive path escapes runtime directory")
            archive.extractall(destination)
    for archive_path in [args.directory / name for name, _ in results if name.startswith('cuda/') and name.endswith('.zip')]:
        with zipfile.ZipFile(archive_path) as archive:
            for info in archive.infolist():
                resolved = (args.directory / ('llama-' + args.profile) / info.filename).resolve()
                if not resolved.is_relative_to((args.directory / ('llama-' + args.profile)).resolve()):
                    raise RuntimeError('Archive path escapes runtime directory')
            archive.extractall(args.directory / ('llama-' + args.profile))
    manifest = {"profile": args.profile, "transcriptionModel": f'models/ggml-{args.speech_model}.bin', "assets": [{"path": name, "bytes": size} for name, size in results], "sources": verified}
    (args.directory / ('manifest-' + args.profile + '.json')).write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print("Runtime assets prepared; install the pinned voice worker requirements separately.", flush=True)

if __name__ == "__main__":
    main()
