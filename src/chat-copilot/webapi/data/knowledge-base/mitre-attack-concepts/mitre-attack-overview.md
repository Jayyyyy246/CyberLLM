# MITRE ATT&CK Concepts — Defensive Mapping

Category: mitre-attack-concepts
Document ID: KB-ATTACK-001

## Tactics vs. Techniques
- **Tactics** represent the adversary's technical goal (the *why*), such as Initial Access, Persistence, Credential Access, or Exfiltration.
- **Techniques** represent *how* an adversary achieves a tactic (for example, Valid Accounts or Scheduled Task/Job), and **sub-techniques** provide more specific implementations.

## Defensive Usage
- Security teams use ATT&CK to map existing **log sources and detection rules** against tactics and identify coverage gaps.
- Prioritize mitigations that break multiple techniques simultaneously, such as MFA, least privilege, application allowlisting, and strong network segmentation.
- Track detections by data source quality (for example, endpoint process creation logs, authentication logs, and DNS telemetry) rather than relying solely on static file hashes.
