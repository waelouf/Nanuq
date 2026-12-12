# Security Policy

Thank you for helping keep Nanuq and its users safe.

## Supported Versions

Security fixes are provided for the most recent release line. Older
versions should be upgraded before reporting issues against them.

| Version | Supported          |
| ------- | ------------------ |
| 2.0.x   | :white_check_mark: |
| < 2.0   | :x:                |

## Reporting a Vulnerability

**Please do not open a public GitHub issue for security vulnerabilities.**

Report security issues privately using GitHub's coordinated disclosure flow:

1. Go to the repository's **Security** tab.
2. Click **Report a vulnerability** (GitHub Private Vulnerability Reporting).
3. Provide as much detail as you can:
   - A description of the issue and its impact.
   - Steps to reproduce or a proof of concept.
   - Affected version(s) and environment (OS, deployment method).
   - Any suggested remediation, if known.

If you are unable to use Private Vulnerability Reporting, you may open a
minimal public issue that contains **no exploit details** asking a maintainer
to open a private channel.

## What to Expect

- **Acknowledgement** of your report within **3 business days**.
- An initial assessment and severity triage within **7 business days**.
- Coordinated disclosure: we will agree on a disclosure timeline with you and
  credit you in the advisory unless you prefer to remain anonymous.
- Confirmed vulnerabilities are tracked to a fix and published as a GitHub
  Security Advisory once a patched release is available.

## Scope

In scope:

- The Nanuq backend (`Nanuq.WebApi` and supporting projects).
- The Nanuq frontend (`nanuq-app`).
- Official Docker images and Kubernetes manifests published from this
  repository.

Out of scope:

- Vulnerabilities in third-party platforms Nanuq connects to (Kafka, Redis,
  RabbitMQ, AWS, Azure) — report those to the respective vendors.
- Issues that require a pre-compromised host or physical access.
- Findings against unsupported versions (see the table above).

## Handling of Credentials

Nanuq stores platform connection credentials encrypted at rest. When reporting
issues, **never include real credentials, master keys, or connection strings**
in your report — use redacted or synthetic values.
