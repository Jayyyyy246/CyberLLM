# Linux and Windows Security Hardening Baseline

Category: linux-windows-security
Document ID: KB-OS-001

## Least Privilege and Identity
- **Linux**: Restrict administrative access via `sudo` policies rather than direct `root` SSH login (`PermitRootLogin no`). Enforce SSH key authentication and disable password login on exposed hosts.
- **Windows**: Use dedicated administrator accounts separate from daily-use accounts. Enable Multi-Factor Authentication (MFA) for remote administration and restrict local administrator group membership.

## File and Service Permissions
- Follow least-privilege ACLs on configuration files, credential stores, and scheduled task/cron directories.
- Disable unused services, legacy protocols (such as SMBv1), and unnecessary listening sockets.

## Audit Logging and Telemetry
- **Linux**: Collect `auditd` events, `/var/log/auth.log` (or `journald`), and package change logs in a central read-only log collector.
- **Windows**: Forward Windows Event Logs including Security Event ID `4624` (successful logon), `4625` (failed logon), `4672` (special privileges assigned), and `4688` (process creation with command-line auditing enabled).
- Retain security logs off-host to preserve integrity if a local endpoint is compromised.
