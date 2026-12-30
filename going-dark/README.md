# AgentDeck Offline VM

A separate offline chat launcher. Start creates a Debian guest. End destroys the running guest. It does not change the main AgentDeck moon switch or control other applications.

## On this PC

Open **AgentDeck Offline VM** on the desktop and click **Start offline VM**. Wait for the model check. Send one question at a time, up to 2,048 UTF-8 bytes. End the session before opening another. No remote or tool actions are available. To use Venice, open ordinary AgentDeck separately and review what you choose to send there.

## Fresh Windows installation

Use a trusted x86-64 Windows computer with virtualization enabled, Python 3.11+ with Tk, an initialized Ubuntu-24.04 WSL2 distribution, nested KVM access, at least 12 GiB available to WSL and 20 GiB free disk. The installer is for a new guest only. It downloads Debian packages, pinned llama.cpp binaries and 4.69 GB of Qwen weights. Review the scripts first. On the tested machine the equivalent steps were executed individually. Do not repeat them on an installed guest.

From this directory in PowerShell run

    python -c "import tkinter"
    wsl -d Ubuntu-24.04 -u root -- test -c /dev/kvm
    wsl -d Ubuntu-24.04 -u root -- bash host/provision.sh
    wsl -d Ubuntu-24.04 -- python3 -B -m unittest discover -s tests
    wsl -d Ubuntu-24.04 -u agentdeckvm --exec /usr/bin/python3 -B tests/live_leak.py
    python -B tests/live_ui.py
    pythonw -B agentdeck/Offline.pyw

Use a clean checkout with LF line endings. Run the leak test with no other guest active. The expected response reports an unexpected network adapter. The UI test does not show a window. It boots the actual VM and sends a calendar question. Do not import the guest firewall or service into Windows or the WSL host.

## Maintenance

For a runtime-only edit with the session closed, run the following commands and repeat the tests. Replace a stale base image with a newly reviewed build to incorporate OS security updates. No updater runs in the guest.

    wsl -d Ubuntu-24.04 -u root -- bash host/build.sh
    wsl -d Ubuntu-24.04 -u root -- install -m755 host/bridge.py /opt/agentdeck-vm/bridge.py

See [scope and limits](docs/threat-model.md), [data flow](docs/architecture.txt), and [compatibility](docs/compatibility.md). Upstream references include the [QEMU invocation manual](https://www.qemu.org/docs/master/system/invocation.html), [systemd execution controls](https://man7.org/linux/man-pages/man5/systemd.exec.5.html), [llama.cpp b13097](https://github.com/ggml-org/llama.cpp/releases/tag/b13097) and [Qwen model revision](https://huggingface.co/Qwen/Qwen2.5-7B-Instruct-GGUF/tree/bb5d59e06d9551d752d08b292a50eb208b07ab1f).
