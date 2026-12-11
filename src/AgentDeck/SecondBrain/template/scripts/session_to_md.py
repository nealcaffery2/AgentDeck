"""Convert a Claude Code JSONL transcript to compact markdown in raw/claude-code.

Hook mode (SessionEnd): reads hook JSON from stdin.
Backfill mode: python session_to_md.py --backfill DAYS
Keeps only user prompts and assistant text. Drops tool calls, tool output, thinking.
"""
import json, os, re, sys, time, glob
from datetime import datetime, timezone

VAULT = os.environ.get("OBSIDIAN_VAULT_PATH") or os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(VAULT, "raw", "claude-code")
ARCHIVE = os.path.join(VAULT, "archive")
MAX_MSG = 6000          # chars per message, longer gets trimmed
MIN_TURNS = 2           # skip sessions with fewer real user prompts

def text_of(content):
    if isinstance(content, str):
        return content
    out = []
    for b in content or []:
        if isinstance(b, dict) and b.get("type") == "text":
            out.append(b.get("text", ""))
    return "\n".join(out)

def clean(t):
    t = re.sub(r"<system-reminder>.*?</system-reminder>", "", t, flags=re.S)
    t = re.sub(r"<(command-name|command-message|command-args|local-command-stdout)>.*?</\1>", "", t, flags=re.S)
    t = t.strip()
    if len(t) > MAX_MSG:
        t = t[:MAX_MSG] + "\n\n[trimmed]"
    return t

def slug(s):
    s = re.sub(r"[^a-zA-Z0-9]+", "-", s.lower()).strip("-")
    return s[:60] or "session"

def convert(path):
    turns, first_ts, cwd, sid, summary = [], None, "", "", ""
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            try:
                e = json.loads(line)
            except Exception:
                continue
            if e.get("type") == "summary" and not summary:
                summary = e.get("summary", "")
            if e.get("type") not in ("user", "assistant") or e.get("isMeta"):
                continue
            sid = sid or e.get("sessionId", "")
            cwd = cwd or e.get("cwd", "")
            first_ts = first_ts or e.get("timestamp")
            msg = e.get("message") or {}
            t = clean(text_of(msg.get("content")))
            if t:
                turns.append((e["type"], t))
    users = [t for r, t in turns if r == "user"]
    if len(users) < MIN_TURNS:
        return None
    if any("SECOND_BRAIN_JOB" in u for u in users[:1]):
        return None
    date = (first_ts or datetime.now(timezone.utc).isoformat())[:10]
    title = summary or users[0].splitlines()[0][:80]
    name = f"{date}-{slug(title)}-{os.path.basename(path)[:8]}.md"
    if os.path.exists(os.path.join(ARCHIVE, "claude-code", name)) or glob.glob(os.path.join(ARCHIVE, "**", name), recursive=True):
        return None  # already processed
    os.makedirs(OUT, exist_ok=True)
    body = [
        "---",
        f"title: \"{title.replace(chr(34), '')}\"",
        "source_type: claude-code-session",
        f"session_id: {sid}",
        f"date: {date}",
        f"cwd: \"{cwd.replace(chr(92), '/')}\"",
        f"turns: {len(users)}",
        "---", "",
    ]
    for r, t in turns:
        body.append("## Me" if r == "user" else "## Claude")
        body.append(t)
        body.append("")
    with open(os.path.join(OUT, name), "w", encoding="utf-8") as f:
        f.write("\n".join(body))
    return name

def main():
    if len(sys.argv) > 2 and sys.argv[1] == "--backfill":
        cutoff = time.time() - int(sys.argv[2]) * 86400
        root = os.path.join(os.path.expanduser("~"), ".claude", "projects")
        n = 0
        for p in glob.glob(os.path.join(root, "**", "*.jsonl"), recursive=True):
            if os.path.getmtime(p) >= cutoff and "subagents" not in p.replace("\\", "/"):
                if convert(p):
                    n += 1
        print(f"converted {n}")
        return
    if os.environ.get("SECOND_BRAIN_JOB"):
        return  # never capture the translate job itself
    try:
        data = json.load(sys.stdin)
    except Exception:
        return
    p = data.get("transcript_path")
    if p and os.path.exists(p):
        convert(p)

if __name__ == "__main__":
    main()
