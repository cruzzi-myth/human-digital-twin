#!/bin/bash
# deploy.sh — Human Digital Twin GitHub deploy with pre-flight checks
# Run with: bash deploy.sh

set -e  # Exit immediately on any error

# ─── Colors ───────────────────────────────────────────────────────────────────
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m'

pass() { echo -e "${GREEN}  ✅ $1${NC}"; }
fail() { echo -e "${RED}  ❌ ABORT: $1${NC}"; exit 1; }
warn() { echo -e "${YELLOW}  ⚠️  $1${NC}"; }
info() { echo -e "${BLUE}  ➜  $1${NC}"; }

echo ""
echo -e "${BLUE}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
echo -e "${BLUE}  Human Digital Twin — Deploy Pre-Flight Checks${NC}"
echo -e "${BLUE}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
echo ""

# ─── CHECK 1: Confirm correct directory ───────────────────────────────────────
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"
info "Working directory: $SCRIPT_DIR"
if [[ "$SCRIPT_DIR" != *"human-digital-twin"* ]]; then
  fail "Not running from the human-digital-twin folder.\n  Got: $SCRIPT_DIR\n  Fix: cd into the human-digital-twin folder and run bash deploy.sh again."
fi
pass "Correct directory confirmed"

# ─── CHECK 2: Required project files exist ────────────────────────────────────
info "Checking required project files..."
REQUIRED=("README.md" "portfolio-card.html" "architecture-diagram.html" "demo/Program.cs" "samples/DifferentialPrivacy.cs")
MISSING=0
for f in "${REQUIRED[@]}"; do
  if [ ! -f "$f" ]; then warn "Missing: $f"; MISSING=$((MISSING+1)); fi
done
[ $MISSING -gt 0 ] && fail "$MISSING required file(s) missing. Project folder is incomplete."
pass "All required files present"

# ─── CHECK 3: File count sanity check ────────────────────────────────────────
FILE_COUNT=$(find . -not -path "./.git/*" -not -name ".DS_Store" -type f | wc -l | tr -d ' ')
info "Files found: $FILE_COUNT"
[ "$FILE_COUNT" -lt 10 ] && fail "Only $FILE_COUNT files found — expected 10+. Wrong folder?"
[ "$FILE_COUNT" -gt 500 ] && fail "$FILE_COUNT files found — way too many. git add would scan your whole Mac. Aborting."
pass "File count OK ($FILE_COUNT files)"

# ─── CHECK 4: No stray .git in home directory ─────────────────────────────────
info "Checking for stray .git in home folder..."
if [ -d "$HOME/.git" ]; then
  warn "Stray .git found at $HOME/.git — removing it..."
  rm -rf "$HOME/.git"
  pass "Removed stray home .git"
else
  pass "No stray git repo in home folder"
fi

# ─── CHECK 5: Existing .git points to correct root ────────────────────────────
if [ -d ".git" ]; then
  GIT_ROOT=$(git rev-parse --show-toplevel 2>/dev/null || echo "unknown")
  info "Existing git root: $GIT_ROOT"
  if [ "$GIT_ROOT" != "$SCRIPT_DIR" ]; then
    warn "git root mismatch — reinitializing..."
    rm -rf .git
  else
    pass "git root is correct"
  fi
fi

# ─── CHECK 6: GitHub reachable ────────────────────────────────────────────────
info "Checking GitHub connectivity..."
if ! curl -sf --max-time 5 https://github.com > /dev/null; then
  fail "Cannot reach github.com — check your internet connection."
fi
pass "GitHub is reachable"

echo ""
echo -e "${BLUE}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
echo -e "${GREEN}  All checks passed — starting deployment${NC}"
echo -e "${BLUE}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
echo ""

# ─── DEPLOY ───────────────────────────────────────────────────────────────────
info "Initializing git..."
git init

info "Staging files..."
echo ".nvm" >> .gitignore
git rm --cached .nvm 2>/dev/null || true
git add .

STAGED=$(git diff --cached --name-only | wc -l | tr -d ' ')
info "Files staged: $STAGED"
[ "$STAGED" -lt 5 ] && fail "Only $STAGED files staged — git add may have failed."
pass "Staging complete ($STAGED files)"

info "Committing..."
git -c user.email="cruzstudiosart@gmail.com" -c user.name="cruzzi-myth" \
  commit -m "feat: Human Digital Twin — biometric observability platform with differential privacy"
pass "Commit created"

info "Connecting to GitHub..."
git remote remove origin 2>/dev/null || true
git remote add origin https://github.com/cruzzi-myth/human-digital-twin.git
git branch -M master
pass "Remote set"

echo ""
info "Pushing — enter your Personal Access Token when prompted for password..."
echo ""
git push -u origin master

echo ""
echo -e "${GREEN}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
echo -e "${GREEN}  🎉 Deploy complete!${NC}"
echo -e "${GREEN}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
echo ""
echo "  Repo:      https://github.com/cruzzi-myth/human-digital-twin"
echo "  Portfolio: https://cruzzi-myth.github.io/human-digital-twin/portfolio-card.html"
echo "  Diagram:   https://cruzzi-myth.github.io/human-digital-twin/architecture-diagram.html"
echo ""
echo "  NEXT STEP: Enable GitHub Pages"
echo "  Go to: https://github.com/cruzzi-myth/human-digital-twin/settings/pages"
echo "  Set: Branch = master, Folder = / (root), click Save"
echo ""
