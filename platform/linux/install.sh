#!/usr/bin/env bash
set -euo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ "${EUID}" -ne 0 ]; then
  echo "Запустите установку через sudo:"
  echo "  sudo ./install.sh"
  exit 1
fi

REAL_USER="${SUDO_USER:-${USER}}"
REAL_HOME="$(getent passwd "${REAL_USER}" 2>/dev/null | cut -d: -f6 || true)"
if [ -z "${REAL_HOME}" ]; then
  REAL_HOME="$(eval echo "~${REAL_USER}")"
fi
REAL_GROUP="$(id -gn "${REAL_USER}" 2>/dev/null || echo "${REAL_USER}")"

if ! command -v python3 >/dev/null 2>&1; then
  echo "Не найден python3. Установите его:"
  echo "  sudo apt install python3    # Ubuntu/Debian"
  echo "  sudo dnf install python3    # Fedora"
  echo "  sudo pacman -S python       # Arch"
  exit 1
fi

python3 "${DIR}/patcher.py" install \
  --platform linux \
  --mod-dir "${REAL_HOME}/.config/YandexMusicMod" \
  --owner "${REAL_USER}:${REAL_GROUP}" \
  "$@"

echo
echo "Готово. Запустите Яндекс Музыку."
echo "Кнопка «Настройки мода» появится внизу левого меню."
