#!/bin/sh
set -eu
umask 077

: "${ConnectionStrings__Portal:?Compose must provide the SQL Server connection}"
: "${Demo__Password:?Compose must provide the demo password}"

if [ ! -s /certs/localhost.key ] || ! openssl x509 -checkend 86400 -noout -in /certs/localhost.crt >/dev/null 2>&1; then
    openssl req -x509 -newkey rsa:2048 -nodes -days 365 \
        -subj '/CN=localhost' -addext 'subjectAltName=DNS:localhost,IP:127.0.0.1' \
        -keyout /certs/localhost.key -out /certs/localhost.crt 2>/dev/null
fi

dotnet server.dll --migrate
dotnet server.dll --seed-demo
dotnet server.dll --seed-demo-openings
unset Demo__Password
exec dotnet server.dll
