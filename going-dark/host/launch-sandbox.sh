#!/bin/sh
set -eu
cd /opt/agentdeck-vm
test "$(id -un)" = agentdeckvm || exit 20
test -r /dev/kvm && test -w /dev/kvm || exit 21
test -r weights.img && test -r guest.img || exit 22
ulimit -c 0
set -- "$@"
case "$#" in
0) set -- -nic none ;;
1) test "$1" = --test-adapter || exit 23
   set -- -netdev hubport,id=test,hubid=1 -device virtio-net-pci,netdev=test ;;
*) exit 23 ;;
esac
exec env -i PATH=/usr/bin:/bin HOME=/nonexistent /usr/bin/qemu-system-x86_64 \
  -nodefaults -no-user-config -machine q35,accel=kvm -cpu host -m 7424 -smp 4 \
  -display none -monitor none -serial stdio -no-reboot "$@" \
  -kernel vmlinuz -initrd initrd \
  -append 'root=/dev/vda rootfstype=ext4 ro console=tty0 quiet ipv6.disable=1 panic=1 systemd.volatile=state systemd.show_status=false' \
  -drive file=guest.img,format=raw,if=virtio,readonly=on \
  -drive file=weights.img,format=raw,if=virtio,readonly=on \
  -sandbox on,obsolete=deny,elevateprivileges=deny,spawn=deny,resourcecontrol=deny
