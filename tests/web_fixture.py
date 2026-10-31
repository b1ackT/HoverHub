"""Local, silent HTML5 media fixture; no external assets."""
import http.server
import io
import sys
import wave

data = io.BytesIO()
with wave.open(data, 'wb') as audio:
    audio.setnchannels(1)
    audio.setsampwidth(2)
    audio.setframerate(8000)
    audio.writeframes(b'\0\0' * 8000 * 30)


class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        media = self.path == '/silent.wav'
        body = data.getvalue() if media else b'''<!doctype html><meta charset="utf-8"><title>HoverHub local playback check</title><style>body{background:#17191d;color:#eee;font:20px sans-serif;padding:32px}</style><h1>HoverHub HTML5 playback check</h1><video controls muted preload="auto" src="/silent.wav"></video>'''
        start, end = 0, len(body) - 1
        if media and self.headers.get('Range', '').startswith('bytes='):
            first, last = self.headers['Range'][6:].split('-', 1)
            start = int(first or 0)
            end = min(int(last) if last else end, end)
            self.send_response(206)
            self.send_header('Content-Range', f'bytes {start}-{end}/{len(body)}')
        else:
            self.send_response(200)
        body = body[start:end + 1]
        self.send_header('Accept-Ranges', 'bytes')
        self.send_header('Content-Type', 'audio/wav' if media else 'text/html; charset=utf-8')
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass


http.server.ThreadingHTTPServer(('127.0.0.1', int(sys.argv[1])), Handler).serve_forever()
