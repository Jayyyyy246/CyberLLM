# Incident Response Playbook (Synthetic Lab Reference)

Category: incident-response
Document ID: KB-IR-001

## Standard Lifecycle Phases
1. **Preparation**: Maintain an updated asset inventory, contact roster, isolated backup strategy, and tested playbooks.
2. **Detection and Triage**: Validate alerts, determine scope, assign a severity level (`SEV-1` critical to `SEV-4` low), and open an incident ticket.
3. **Containment**: Limit blast radius using reversible actions first (such as network isolation or revoking compromised session tokens) while preserving volatile evidence.
4. **Eradication**: Remove root cause artifacts, rotate exposed credentials, and patch exploited weaknesses.
5. **Recovery**: Restore systems from known-good backups, verify integrity, and monitor closely for recurrence.
6. **Lessons Learned**: Conduct a blameless post-incident review within 5 business days to update detections and controls.

## Synthetic Lab Escalation Reference
- For `SEV-1` incidents in the fictional Cobalt Lab, notify the **SOC Duty Lead** within **15 minutes** and record all triage notes in the **Blue-Room Incident Log**.
