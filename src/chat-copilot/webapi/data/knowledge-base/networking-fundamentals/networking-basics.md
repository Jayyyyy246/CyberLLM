# Networking Fundamentals — Defensive Reference

Category: networking-fundamentals
Document ID: KB-NET-001

## Transport Layer Basics
- **TCP (Transmission Control Protocol)** provides reliable, ordered delivery using a three-way handshake (`SYN`, `SYN-ACK`, `ACK`). Common defensive services include SSH (`22/TCP`) and HTTPS (`443/TCP`).
- **UDP (User Datagram Protocol)** is connectionless and low-overhead. Common services include DNS lookups (`53/UDP`) and NTP time synchronization (`123/UDP`).

## Encryption and Integrity
- **TLS 1.3** protects data in transit with modern cipher suites and removes legacy insecure algorithms. Organizations should disable TLS 1.0 and TLS 1.1 on external endpoints.
- **DNSSEC** adds cryptographic signatures to DNS records so resolvers can verify responses were not altered in transit.

## Network Segmentation and Firewalls
- Apply a **default-deny inbound** firewall policy and explicitly allow only required ports, protocols, and source subnets.
- Separate management interfaces (SSH/RDP/admin consoles) from public-facing workloads using dedicated VLANs or jump hosts with MFA.
- Monitor DNS query logs and egress firewall logs for unusual outbound destinations or high-frequency beaconing.
