#!/bin/sh
# OmniCard - the server half of .vscode/deploy-docker.ps1 (the "Publish to Docker Server" VS Code task),
# which copies this file, the image and docker-compose.yml into ~/omnicard/upload and runs it there.
#
#   deploy-docker.sh check <install dir>             can this server take the install? (changes nothing)
#   deploy-docker.sh install <install dir> <version> load the image and (re)start the compose project
#   deploy-docker.sh port <install dir>              print the port the app is published on
#
# Plain POSIX sh: the server may have no bash. Runs as the signed-in user, or through sudo.
set -eu

mode=$1
dir=$2
fail() { echo "$*" >&2; exit 1; }

if [ "$mode" = check ]; then
    case "$(uname -m)" in
        x86_64|amd64) ;;
        *) fail "This server is $(uname -m). OmniCard and SQL Server need an x86-64 server." ;;
    esac
    docker compose version >/dev/null 2>&1 ||
        fail "Docker Compose v2 isn't installed on the server (package docker-compose-plugin)."
    # SQL Server only takes its password when its volume is first created, so a new .env can't open old data.
    if [ ! -f "$dir/.env" ] && docker volume inspect omnicard_mssql-data >/dev/null 2>&1; then
        fail "The server already has OmniCard data (volume omnicard_mssql-data), but no $dir/.env with its database password. Copy the .env of that install to $dir/.env, then run the task again."
    fi
    exit 0
fi

cd "$dir"
if [ "$mode" = port ]; then
    docker compose port omnicard-web 8080 | head -n 1 | sed 's/.*://'
    exit 0
fi

version=$3
upload="$dir/upload"

echo "Loading the image"
docker load -i "$upload/image.tar"
rm -f "$upload/image.tar"

if [ -f docker-compose.yml ] && ! cmp -s docker-compose.yml "$upload/docker-compose.yml"; then
    cp docker-compose.yml docker-compose.yml.bak
    echo "docker-compose.yml changed; the old one is docker-compose.yml.bak"
fi
cp "$upload/docker-compose.yml" docker-compose.yml

if [ ! -f .env ]; then
    # First install: a random SQL Server password that lives only here. "Aa1" + hex meets its complexity rule.
    password="Aa1$(od -An -N20 -tx1 /dev/urandom | tr -d ' \n')"
    (umask 077; sed "s/^MSSQL_SA_PASSWORD=.*/MSSQL_SA_PASSWORD=$password/" "$upload/env.example" > .env)
    echo "Created $dir/.env with a new database password"
fi
# Rewritten in place (not sed -i) so the file keeps its owner and mode.
settings=$(grep -v '^OMNICARD_VERSION=' .env || true)
printf '%s\nOMNICARD_VERSION=%s\n' "$settings" "$version" > .env
# Through sudo the files would be root's: give them to the owner of the folder.
chown "$(stat -c %u:%g "$dir")" .env docker-compose.yml 2>/dev/null || true

echo "Starting OmniCard (the first time also downloads SQL Server, about 1.5 GB)"
if ! docker compose up -d --no-build --quiet-pull --wait --wait-timeout 600; then
    docker compose ps -a || true
    docker compose logs --tail 60 || true
    fail "OmniCard didn't start - see the log above."
fi
docker compose ps
