"""Higgs Audio v2 behind the same small API AgentDeck uses for Fish Speech.

GET  /v1/health        -> {"status": "ok"}
POST /v1/tts  (JSON)   -> audio/wav.  {"text": "...", "references": [{"audio": "<base64 wav>", "text": "its transcript"}]}
A reference clip fixes the voice; without one Higgs picks a voice from the description below.
Loads the model once at start. Run with the voice runtime's Python:
  python higgs_server.py --checkpoints <dir> --listen 127.0.0.1:7862
"""
import argparse
import io
import json
import os
import sys
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np
import soundfile as sf
import torch

# Jarvis's voice, described in words (no recording of a real person is used).
DEFAULT_VOICE = (
    "He speaks with a refined, calm British accent and a dry, understated wit. "
    "His delivery is polished, articulate and measured, warm but precise, like a trusted assistant. Very clear audio."
)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--checkpoints", required=True)
    parser.add_argument("--listen", default="127.0.0.1:7862")
    args = parser.parse_args()

    from boson_multimodal.data_types import AudioContent, ChatMLSample, Message
    from boson_multimodal.serve.serve_engine import HiggsAudioServeEngine

    device = "cuda" if torch.cuda.is_available() else "cpu"
    engine = HiggsAudioServeEngine(
        os.path.join(args.checkpoints, "higgs-audio-v2-generation-3B-base"),
        os.path.join(args.checkpoints, "higgs-audio-v2-tokenizer"),
        device=device,
    )
    lock = threading.Lock()  # one GPU, one sentence at a time

    def speak(text, reference):
        scene = "Audio is recorded from a quiet room."
        if not reference:
            scene += "\n\nSPEAKER0: " + DEFAULT_VOICE
        messages = [Message(role="system", content="Generate audio following instruction.\n\n<|scene_desc_start|>\n" + scene + "\n<|scene_desc_end|>")]
        if reference:  # voice cloning: the clip and its words come first, as an earlier turn
            messages += [Message(role="user", content=reference["text"]),
                         Message(role="assistant", content=AudioContent(raw_audio=reference["audio"], audio_url=""))]
        sample = ChatMLSample(messages=messages + [Message(role="user", content=text)])
        with lock:
            out = engine.generate(chat_ml_sample=sample, max_new_tokens=2048, temperature=0.3, top_p=0.95, top_k=50,
                                  stop_strings=["<|end_of_text|>", "<|eot_id|>"])
        buffer = io.BytesIO()
        sf.write(buffer, np.asarray(out.audio, dtype=np.float32), out.sampling_rate, format="WAV", subtype="PCM_16")
        return buffer.getvalue()

    class Handler(BaseHTTPRequestHandler):
        def _send(self, code, body, kind):
            self.send_response(code)
            self.send_header("Content-Type", kind)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            if self.path == "/v1/health":
                self._send(200, b'{"status":"ok"}', "application/json")
            else:
                self._send(404, b"{}", "application/json")

        def do_POST(self):
            if self.path != "/v1/tts":
                return self._send(404, b"{}", "application/json")
            try:
                request = json.loads(self.rfile.read(int(self.headers.get("Content-Length", "0"))) or b"{}")
                text = str(request.get("text", "")).strip()
                if not text or len(text) > 4000:
                    return self._send(400, b'{"error":"text must be 1 to 4000 characters"}', "application/json")
                references = request.get("references") or []
                self._send(200, speak(text, references[0] if references else None), "audio/wav")
            except Exception as ex:  # report, keep serving
                self._send(500, json.dumps({"error": str(ex)}).encode(), "application/json")

        def log_message(self, *_):
            pass

    host, port = args.listen.rsplit(":", 1)
    print(f"Higgs Audio v2 ready on {args.listen} ({device})", flush=True)
    ThreadingHTTPServer((host, int(port)), Handler).serve_forever()


if __name__ == "__main__":
    sys.exit(main())
