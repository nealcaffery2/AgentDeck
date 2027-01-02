"""This guest has no outbound route, credentials or tool dispatch."""
def accept(request):
    if not isinstance(request, dict) or set(request) != {"prompt"}:
        raise ValueError("Only offline prompts are accepted")
    text = request["prompt"]
    if type(text) is not str or not text.strip() or len(text.encode()) > 2048:
        raise ValueError("Prompt must contain 1 to 2048 bytes")
    if "<|" in text or "\x00" in text:
        raise ValueError("Reserved input")
    return text
