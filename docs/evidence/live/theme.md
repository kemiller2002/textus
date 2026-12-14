# Runtime themes against real GitHub

Run 2026-12-14T12:45:13.248Z against `https://textus.echelonfoundry.com/`. One unchanged report (`examples/ordinary-markdown-synthetic` on `main`), two themes read from the approved theme source on GitHub. No provider double.

| Theme | Styling revision | Reading text | Reading width | Page (pt) | Left margin (pt) | Pages |
|---|---|---|---|---|---|---|
| clinic-warm | `0ac9c40` | 18px | 448px | 595 x 842 | 72 | 23 |
| ledger-cool | `0ac9c40` | 15px | 557px | 612 x 792 | 36 | 17 |

## clinic-warm

- pass: the theme file came from the approved source at a resolved commit
- pass: reading text has the theme's size
- pass: no inline styles
- pass: Get latest styling asked GitHub for the theme revision and fetched no document
- pass: the printed page has the theme's size
- pass: the printed margin is the theme's
- pass: only GET requests were made

## ledger-cool

- pass: the theme file came from the approved source at a resolved commit
- pass: reading text has the theme's size
- pass: no inline styles
- pass: Get latest styling asked GitHub for the theme revision and fetched no document
- pass: the printed page has the theme's size
- pass: the printed margin is the theme's
- pass: only GET requests were made

All checks passed.
