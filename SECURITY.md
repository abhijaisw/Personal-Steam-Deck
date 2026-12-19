# Security Policy

PersonalDeck lets a phone control a Windows PC, so security reports are taken seriously.

## Reporting a vulnerability

Please **do not** open a public issue. Instead, use GitHub's private reporting:
**Security** tab → **Report a vulnerability** on this repository.

Include what an attacker could do, the steps to reproduce it, and the version or commit you tested. You should get a
reply within a week. Once a fix is released, you will be credited unless you prefer not to be.

## What counts

Anything that lets someone who has **not** paired a phone with the laptop, or whose phone was revoked, do any of these:

- run an action, a command or a script on the laptop
- control the mouse, keyboard, clipboard or power
- read the clipboard, system stats or other data from the laptop
- pair a phone without the laptop owner's approval

Also in scope: a paired phone running something that is not on the laptop's allowlist, or using remote-control
features while remote control is turned off.

## Out of scope

- Someone with full access to the unlocked laptop or to the paired, unlocked phone.
- Scripts you allowlisted yourself doing what they were written to do.
- The browser warning about the dashboard's self-signed certificate (expected for a local-only app).

## Supported versions

Only the latest release gets security fixes.
