#!/bin/bash
set -euo pipefail
src=$(cd "$(dirname "$0")/.." && pwd)
cd /opt/agentdeck-vm
test -f root/etc/debian_version
test -x llama/llama-completion
install -d root/opt/agentdeck/runtime root/opt/llama root/weights root/etc/systemd/journald.conf.d
install -m644 "$src"/runtime/*.py root/opt/agentdeck/runtime/
cp -a llama/. root/opt/llama/
chown -R root:root root/opt/llama
install -m644 "$src/host/offline.nft" root/etc/nftables.conf
install -m644 "$src/host/going-dark.service" root/etc/systemd/system/
install -m755 "$src/host/launch-sandbox.sh" launch
printf '[Journal]\nStorage=none\nForwardToConsole=no\nForwardToSyslog=no\n' >root/etc/systemd/journald.conf.d/offline.conf
printf '/dev/vdb /weights ext4 ro,nodev,nosuid,noexec 0 0\ntmpfs /tmp tmpfs mode=1777,nosuid,nodev 0 0\n' >root/etc/fstab
: >root/etc/resolv.conf
systemctl --root="$PWD/root" enable going-dark.service nftables.service
systemctl --root="$PWD/root" mask apt-daily.timer apt-daily-upgrade.timer systemd-timesyncd.service serial-getty@ttyS0.service getty@tty1.service
cp -L root/boot/vmlinuz-* vmlinuz
cp -L root/boot/initrd.img-* initrd
chmod 644 vmlinuz initrd
mkfs.ext4 -q -F -d root guest.new 2G
chmod 444 guest.new
mv guest.new guest.img
