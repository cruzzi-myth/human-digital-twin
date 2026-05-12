# GitHub Deploy Guide — Human Digital Twin

Everything is built. Two steps to make it live.

---

## Step 1 — Push to GitHub

```bash
cd ~/Documents/Claude/Projects/Human\ Digital\ Twin

# Initialize git
git init
git add .
git commit -m "feat: Human Digital Twin — biometric observability platform with differential privacy"

# Create the repo on GitHub (requires GitHub CLI)
gh repo create human-digital-twin --public --description "Real-time biometric + behavioral correlation engine. Differential privacy, burnout prediction, sub-10ms ingest. Built on .NET 9 and TimescaleDB." --push --source .

# Enable GitHub Pages
gh api repos/cruzzi-myth/human-digital-twin/pages \
  --method POST \
  --field source[branch]=master \
  --field source[path]=/
```

After push, these URLs go live within ~1 minute:
- **Repo**: https://github.com/cruzzi-myth/human-digital-twin
- **Portfolio card**: https://cruzzi-myth.github.io/human-digital-twin/portfolio-card.html
- **Architecture diagram**: https://cruzzi-myth.github.io/human-digital-twin/architecture-diagram.html

---

## Step 2 — Push the updated Professional-portfolio

The project card for Human Digital Twin was already added to `Professional-portfolio-index.html` in the Ellucian project folder.

```bash
cd /tmp/Professional-portfolio   # or wherever you have it cloned
cp ~/Documents/Claude/Projects/Ellucian\ ERP\ Integration\ Engine\ Enterprise\ Paltform/Professional-portfolio-index.html index.html
git add index.html
git commit -m "feat: add Human Digital Twin project card"
git push
```

---

## Without GitHub CLI

Create the repo manually at https://github.com/new:
- Name: `human-digital-twin`
- Visibility: Public

Then push:
```bash
cd ~/Documents/Claude/Projects/Human\ Digital\ Twin
git init
git add .
git commit -m "feat: Human Digital Twin — biometric observability platform with differential privacy"
git remote add origin https://github.com/cruzzi-myth/human-digital-twin.git
git branch -M master
git push -u origin master
```

Enable GitHub Pages: **repo Settings → Pages → Branch: master → / (root) → Save**
