#!/bin/sh
set -eu
umask 077
cd "$(dirname "$0")/.."
if [ -e .env ]; then
    printf '%s\n' 'The existing .env file was preserved.'
    exit 0
fi
command -v openssl >/dev/null || { printf '%s\n' 'Install OpenSSL or fill in .env.example manually.' >&2; exit 1; }
sql_secret=$(openssl rand -hex 24)
demo_secret=$(openssl rand -hex 24)
set -C
printf 'SQL_ADMIN_PASSWORD=Aa1!%s\nDEMO_PASSWORD=Aa1!%s\nPORTAL_PORT=7448\n' "$sql_secret" "$demo_secret" > .env
printf '%s\n' 'Created .env. Read DEMO_PASSWORD there when signing in.'
