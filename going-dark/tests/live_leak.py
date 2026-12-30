"""As the dedicated VM account, test a deliberately attached, isolated adapter."""
import subprocess,json
result=subprocess.run(["/opt/agentdeck-vm/launch","--test-adapter"],stdin=subprocess.DEVNULL,
                      stdout=subprocess.PIPE,timeout=60,check=True)
if json.loads(result.stdout)!={"error":"Unexpected network adapter"}:
    raise SystemExit("FAIL: invalid adapter did not block activation")
print("PASS: attached adapter blocked activation")
