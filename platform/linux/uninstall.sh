#!/usr/bin/env bash
set -euo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ "${EUID}" -ne 0 ]; then
  echo "Запустите удаление через sudo:"
  echo "  sudo ./uninstall.sh"
  exit 1
fi

REAL_USER="${SUDO_USER:-${USER}}"
REAL_HOME="$(getent passwd "${REAL_USER}" 2>/dev/null | cut -d: -f6 || true)"
if [ -z "${REAL_HOME}" ]; then
  REAL_HOME="$(eval echo "~${REAL_USER}")"
fi

if ! command -v python3 >/dev/null 2>&1; then
  echo "Не найден python3."
  exit 1
fi

python3 "${DIR}/patcher.py" restore \
  --platform linux \
  --mod-dir "${REAL_HOME}/.config/YandexMusicMod" \
  --owner "${REAL_USER}" \
  "$@"

echo
echo "Оригинальный app.asar восстановлен."
