# Digital Forensics Fundamentals

Category: digital-forensics
Document ID: KB-FOR-001

## Chain of Custody
- Document every transfer, access, storage location, and analysis step for digital evidence using timestamps and named handlers.
- Work only on **verified forensic copies** of acquired evidence, never directly on the original media.

## Cryptographic Hashing and Integrity
- Calculate cryptographic hashes (such as **SHA-256**) immediately upon acquisition and re-verify hashes before analysis and reporting to prove evidence has not been modified.

## Order of Volatility
- Collect evidence from most volatile to least volatile:
  1. CPU registers and cache
  2. Routing tables, ARP cache, process tables, and active network connections
  3. Temporary file systems and RAM (memory)
  4. Persistent disk storage
  5. Remote logs and archival backups

## Timeline Reconstruction
- Normalize all system, application, and network log timestamps to **UTC** before correlating events across multiple hosts.
