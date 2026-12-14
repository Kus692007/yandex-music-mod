#!/usr/bin/env bash
set -euo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REAL_USER="${SUDO_USER:-${USER}}"
REAL_HOME="$(getent passwd "${REAL_USER}" 2>/dev/null | cut -d: -f6 || true)"
if [ -z "${REAL_HOME}" ]; then
  REAL_HOME="$(eval echo "~${REAL_USER}")"
fi

python3 "${DIR}/patcher.py" status \
  --platform linux \
  --mod-dir "${REAL_HOME}/.config/YandexMusicMod" \
  "$@"
