# Mitmachen bei FamilyHome

Danke für dein Interesse! FamilyHome steht unter der [Apache License 2.0](LICENSE).

## Developer Certificate of Origin (DCO)

Statt eines CLA nutzen wir das [DCO](https://developercertificate.org/). Jeder Commit braucht eine Sign-off-Zeile:

```bash
git commit -s -m "Beschreibung"
```

In the DevContainer, the hook `.githooks/prepare-commit-msg` adds the sign-off automatically (enabled by `.devcontainer/setup-signing.sh`).

Mit dem Sign-off bestätigst du, dass du den Beitrag unter der Projektlizenz einreichen darfst.

Der Pflicht-Check **DCO** prüft jeden Commit im PR. Die Sign-off-Adresse muss mit der Autor-E-Mail übereinstimmen. Fehlt der Sign-off, lässt er sich nachträglich ergänzen:

```bash
git rebase --signoff origin/main
```

Gemergt wird ausschließlich per **Squash-Merge**.

## Ablauf

1. Issue eröffnen oder an ein bestehendes anknüpfen. **Sicherheitslücken bitte nie öffentlich** melden, sondern wie in [SECURITY.md](SECURITY.md) beschrieben.
2. Feature-Branch anlegen und jeden Commit mit Sign-off versehen. Signierte Commits (GPG/SSH) sind empfohlen; auf `main` landet ohnehin ein von GitHub signierter Squash-Commit.
3. **Security Gate lokal ausführen**, es muss grün sein:

   ```bash
   scripts/security-gate.sh
   ```

   The full gate runs only in the DevContainer, where the scanners are installed (see README). Outside it, `scripts/security-gate.sh --quick` runs the .NET checks; the CI then runs the full gate.

4. PR öffnen und die Checkliste im PR-Template ausfüllen. Bei Architekturänderungen gehört eine Aktualisierung von [docs/THREAT-MODEL.md](docs/THREAT-MODEL.md) dazu.

## Grundregeln

- Maßgeblich sind [docs/SPEZIFIKATION.md](docs/SPEZIFIKATION.md) und [docs/SICHERHEIT.md](docs/SICHERHEIT.md).
- Keine Tracking-, Werbe- oder Analyse-SDKs.
- Neue Abhängigkeiten brauchen eine Begründung und eine Apache-2.0-kompatible Lizenz.
