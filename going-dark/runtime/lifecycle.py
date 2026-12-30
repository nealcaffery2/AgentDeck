import json, subprocess, sys, tty, tempfile
from pathlib import Path
from runtime.preflight import preflight
from runtime.policy import accept

MODEL="/weights/qwen2.5-7b-instruct-q4_k_m-00001-of-00002.gguf"

def emit(**obj):
    sys.stdout.buffer.write(json.dumps(obj,ensure_ascii=True).encode()+b"\n")
    sys.stdout.buffer.flush()

def infer(text, limit=256):
    prompt = "<|im_start|>user\n"+text+"<|im_end|>\n<|im_start|>assistant\n"
    cmd = ["/opt/llama/llama-completion","-m",MODEL,"--no-conversation",
           "--no-display-prompt","--no-warmup","-t","4","-c","3072","-n",str(limit),
           "--temp","0","-f",""]
    with tempfile.NamedTemporaryFile(dir="/tmp") as f:
        f.write(prompt.encode())
        f.flush()
        cmd[-1]=f.name
        result = subprocess.run(cmd,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,
                                env={"HOME":"/tmp","TZ":"UTC","LANG":"C.UTF-8"},timeout=240)
    if result.returncode or not result.stdout.strip():
        raise RuntimeError("Local inference failed")
    return result.stdout.decode(errors="replace").strip().removesuffix("[end of text]").strip()

def run():
    tty.setraw(0)
    try:
        preflight()
        if not Path(MODEL).is_file():
            raise RuntimeError("No offline model")
        if "may" not in infer("Which month comes after April? Answer in one word.",8).lower().strip(".!").split():
            raise RuntimeError("Model answer check failed")
    except RuntimeError as exc:
        emit(error=str(exc))
        return
    except Exception as exc:
        emit(error="Activation failed: "+type(exc).__name__)
        return
    emit(ready=True)
    for _ in range(100):
        line=sys.stdin.buffer.readline(16385)
        if not line or len(line)>16384:
            break
        try:
            req=json.loads(line)
            if req=={"exit":True}:
                break
            text=accept(req)
            preflight()
            emit(answer=infer(text))
        except ValueError:
            emit(error="Invalid offline request")
        except Exception:
            emit(error="Session stopped during verification or inference")
            break

if __name__=="__main__":
    run()
