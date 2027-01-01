// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

/**
 * Synthetic, non-sensitive log samples for manual testing in the Security Log Analyst UI.
 * Uses only fictional account names and RFC 5737 documentation IP addresses.
 */

export const SYNTHETIC_WINDOWS_LOG_SAMPLE = [
    '2026-12-26T10:00:00Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on',
    '2026-12-26T10:00:05Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on',
    '2026-12-26T10:00:10Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on',
    '2026-12-26T10:00:22Z EventID=4624 User=alice.synth SourceIP=192.0.2.10 An account was successfully logged on',
    '2026-12-26T10:01:02Z EventID=4672 User=alice.synth SourceIP=192.0.2.10 Special privileges assigned to new logon',
].join('\n');

export const SYNTHETIC_LINUX_LOG_SAMPLE = [
    '2026-12-26T11:00:01Z sshd[4102]: Failed password for bob.synth from 198.51.100.24 port 50214 ssh2',
    '2026-12-26T11:00:06Z sshd[4105]: Failed password for bob.synth from 198.51.100.24 port 50218 ssh2',
    '2026-12-26T11:00:12Z sshd[4109]: Failed password for bob.synth from 198.51.100.24 port 50221 ssh2',
    '2026-12-26T11:00:29Z sshd[4114]: Accepted password for bob.synth from 198.51.100.24 port 50230 ssh2',
    '2026-12-26T11:01:10Z sudo: bob.synth : TTY=pts/0 ; PWD=/home/bob.synth ; USER=root ; COMMAND=/usr/bin/cat /etc/audit/auditd.conf',
].join('\n');
