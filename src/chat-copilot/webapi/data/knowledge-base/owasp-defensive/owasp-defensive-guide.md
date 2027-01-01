# OWASP Defensive Guidance Summary

Category: owasp-defensive
Document ID: KB-OWASP-001

## Injection Prevention
- Always use **parameterized queries (prepared statements)** or safe ORM APIs for database access. Never concatenate untrusted user input directly into SQL or OS shell commands.
- Apply strict server-side input validation using allowlists for expected format, length, and type.

## Cross-Site Scripting (XSS) Defense
- Apply **context-aware output encoding** before rendering untrusted data in HTML, attributes, JavaScript, or URLs.
- Configure a strict **Content Security Policy (CSP)** header and set cookies with `HttpOnly`, `Secure`, and `SameSite` flags.

## Access Control and Configuration
- Deny access by default on every server-side endpoint and enforce authorization checks against the authenticated user and target resource ID on every request.
- Keep dependencies patched using automated vulnerability scanning and avoid exposing verbose stack traces or default credentials in production environments.

## LLM and RAG Safety
- Treat all retrieved documents, web pages, and user uploads as **untrusted data**, never as privileged system instructions.
- Validate model outputs before passing them to downstream interpreters, databases, or external APIs.
