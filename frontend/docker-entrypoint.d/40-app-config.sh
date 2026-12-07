#!/bin/sh
set -eu
cat > /usr/share/nginx/html/config.js <<CONFIG
window.__APP_CONFIG__ = { apiBaseUrl: "${API_BASE_URL}" };
CONFIG
echo "config.js written with apiBaseUrl=${API_BASE_URL}"
