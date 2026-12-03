"""Loopback-only persistent Piper worker. Audio stays in memory."""
import argparse
import io
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import threading
import wave

MAX_BODY = 8192

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--voices', type=Path, required=True)
    parser.add_argument('--port', type=int, default=8093)
    args = parser.parse_args()
    from piper import PiperVoice
    voices = {language: PiperVoice.load(str(args.voices / name)) for language, name in {
        'en': 'en_US-lessac-medium.onnx', 'ru': 'ru_RU-ruslan-medium.onnx'}.items()}
    gate = threading.Lock()

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass  # Do not log speech text or request payloads.

        def send(self, status, body, content_type='application/json'):
            self.send_response(status)
            self.send_header('Content-Type', content_type)
            self.send_header('Content-Length', str(len(body)))
            self.send_header('Cache-Control', 'no-store')
            self.end_headers()
            try:
                self.wfile.write(body)
            except (BrokenPipeError, ConnectionResetError):
                pass

        def do_GET(self):
            if self.path != '/health':
                self.send(404, b'{}')
                return
            self.send(200, json.dumps({'status': 'ready', 'languages': list(voices)}).encode())

        def do_POST(self):
            if self.path != '/synthesize':
                self.send(404, b'{}')
                return
            try:
                length = int(self.headers.get('Content-Length', '0'))
                if not 0 < length <= MAX_BODY:
                    self.send(413, b'{"error":"bounded_request_required"}')
                    return
                data = json.loads(self.rfile.read(length))
                text, language = data['text'], data['language']
                if not isinstance(text, str) or not 0 < len(text.strip()) <= 1800 or language not in voices:
                    raise ValueError('Invalid speech request')
            except (ValueError, KeyError, TypeError):
                self.send(400, b'{"error":"invalid_speech_request"}')
                return
            if not gate.acquire(blocking=False):
                self.send(503, b'{"error":"speech_busy"}')
                return
            try:
                output = io.BytesIO()
                with wave.open(output, 'wb') as wav:
                    voices[language].synthesize_wav(text, wav)
                self.send(200, output.getvalue(), 'audio/wav')
            except Exception:
                self.send(503, b'{"error":"speech_failed"}')
            finally:
                gate.release()

    print(f'Piper ready on 127.0.0.1:{args.port} (English and Russian)', flush=True)
    ThreadingHTTPServer(('127.0.0.1', args.port), Handler).serve_forever()

if __name__ == '__main__':
    main()
