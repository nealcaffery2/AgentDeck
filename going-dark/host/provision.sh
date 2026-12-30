#!/bin/bash
# Fresh install only. No host firewall or VPN changes.
set -euo pipefail
src=$(cd "$(dirname "$0")/.." && pwd)
test "$(id -u)" = 0
test -c /dev/kvm
test ! -e /opt/agentdeck-vm
if id agentdeckvm >/dev/null 2>&1; then echo "Existing VM account. Stop."; exit 1; fi
python3 -c 'import os,fcntl; assert fcntl.ioctl(os.open("/dev/kvm",2),0xae00,0)==12'
export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y --no-install-recommends qemu-system-x86 debootstrap debian-archive-keyring curl ca-certificates e2fsprogs
useradd -r -M -G kvm -s /usr/sbin/nologin agentdeckvm
mkdir /opt/agentdeck-vm
cd /opt/agentdeck-vm
debootstrap --variant=minbase --include=python3-minimal,python3,libseccomp2,nftables,linux-image-cloud-amd64,systemd-sysv,initramfs-tools,ca-certificates,libgomp1 trixie root https://deb.debian.org/debian
mkdir weights llama
curl --retry 3 -fsSL https://github.com/ggml-org/llama.cpp/releases/download/b13097/llama-b13097-bin-ubuntu-x64.tar.gz -o llama.tar.gz
echo '9bdb179e186723024e6f5f3fc4a43218378c08abdb06bb7b244d52f13019ab4d  llama.tar.gz'|sha256sum -c -
tar xzf llama.tar.gz --strip-components=1 --no-same-owner -C llama
for n in 1 2; do
  f="qwen2.5-7b-instruct-q4_k_m-0000$n-of-00002.gguf"
  curl --retry 3 -fsSL "https://huggingface.co/Qwen/Qwen2.5-7B-Instruct-GGUF/resolve/bb5d59e06d9551d752d08b292a50eb208b07ab1f/$f" -o "weights/$f"
done
sha256sum -c "$src/host/weights.sha256"
mkfs.ext4 -q -F -d weights weights.img 5G
chmod 444 weights.img
install -m755 "$src/host/bridge.py" bridge.py
bash "$src/host/build.sh"
