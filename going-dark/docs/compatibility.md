# Compatibility

Tested on Windows 11 Pro, Ubuntu-24.04 WSL2 with /dev/kvm and a nested Debian 13 x86-64 guest. The installation uses the host's existing WSL distribution. The Windows launcher requires Python 3.11+ and Tk. Native Linux host use needs KVM, the agentdeckvm account and permission to launch the bridge under that identity. Native GUI integration is untested.

Tails, Whonix and Qubes disposable VMs are unverified. Nested KVM may be unavailable or prohibited. The launcher stops without it. Do not override the platform firewall or install these guest units on the host. There is no automatic path to a less isolated environment.
