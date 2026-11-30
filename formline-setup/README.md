# Formline Setup 1.2 — native preview
The original Formline logo is drawn from the exact SVG path and palette, and the original application icon is embedded at build time. A native three-stage WPF wizard uses full-row keyboard-accessible selection controls and verified release packages. It does not require Node or Python on the user's PC.

The client-build-input.zip is a recovered, client-only build snapshot (Steam 0.9.0, Discord 1.8.0, Rich Presence 0.1.0). Backend deployment sources and credentials are not included. These packages are previews, not fully validated production releases. GitHub Actions compiles and publishes each app independently; the setup fetches verified published packages using their GitHub asset SHA-256 digests. The setup's own updates replace its per-user installed copy, with a Start Menu shortcut. Apps not yet published explain their status when selected.

Native CI performs parser and actual WPF selection-control smoke tests before releasing the setup. End-to-end live application testing remains outstanding.
