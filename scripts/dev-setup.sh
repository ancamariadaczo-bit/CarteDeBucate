#!/bin/sh

# Gets a checkout or worktree ready to build, test and run the backend. Safe to
# run again. Run it from anywhere in the repository, then start the app with
# ./scripts/dev-run.sh.
#
# A step that needs a person (installing the SDK, trusting the certificate)
# stops the script with the command to run.

set -eu

# The Node major version CI uses, from .github/workflows/tests.yml.
CI_NODE_MAJOR=22

# The main checkout keeps these ports, because the Chrome extension is
# hard-coded to https://localhost:7080.
MAIN_HTTP_PORT=5080
MAIN_HTTPS_PORT=7080

REPO_ROOT=$(git rev-parse --show-toplevel)
WEB_PROJECT="$REPO_ROOT/CarteDeBucate.Web"
PORTS_FILE="$REPO_ROOT/.dev-ports"

cd "$REPO_ROOT"

echo "==> .NET 10 SDK"
if ! command -v dotnet >/dev/null 2>&1 || ! dotnet --list-sdks | grep -q '^10\.'; then
    echo "The .NET 10 SDK is missing. Install it, then run this script again:"
    echo "  macOS: brew install dotnet@10"
    echo "  other: https://dotnet.microsoft.com/download/dotnet/10.0"
    exit 1
fi

echo "==> Node.js"
if ! command -v node >/dev/null 2>&1; then
    echo "Node.js is missing. Install Node $CI_NODE_MAJOR, then run this script again."
    exit 1
fi
NODE_MAJOR=$(node -p 'process.versions.node.split(".")[0]')
if [ "$NODE_MAJOR" != "$CI_NODE_MAJOR" ]; then
    echo "Warning: Node $NODE_MAJOR is active, CI uses Node $CI_NODE_MAJOR."
fi

echo "==> Restore"
dotnet restore

echo "==> Jwt:Key in user secrets"
if dotnet user-secrets list --project "$WEB_PROJECT" | grep -q '^Jwt:Key = '; then
    echo "Jwt:Key is already set."
else
    # Piped as JSON so the key never appears in a command line or the output.
    printf '{"Jwt:Key":"%s"}' "$(openssl rand -base64 48)" \
        | dotnet user-secrets set --project "$WEB_PROJECT" >/dev/null
    echo "Jwt:Key was set to a new random value."
fi

echo "==> Git hooks"
"$REPO_ROOT/scripts/setup-git-hooks.sh"

echo "==> JavaScript dependencies"
(cd "$REPO_ROOT/CarteDeBucate.ChromeExtension" && npm ci)

echo "==> HTTPS development certificate"
if dotnet dev-certs https --check --trust >/dev/null 2>&1; then
    echo "The certificate is trusted."
elif [ "$(uname -s)" = "Darwin" ]; then
    echo "The HTTPS development certificate is not trusted. A person must run"
    echo "this once (it asks for their password), then run this script again:"
    echo "  dotnet dev-certs https --trust"
    exit 1
else
    # Outside macOS, `--trust` cannot trust the certificate for every client,
    # so the check always fails there, also on cloud agents. Make sure a
    # certificate exists so the app starts, and carry on.
    dotnet dev-certs https >/dev/null
    echo "Warning: the HTTPS development certificate is not trusted on this system."
    echo "The app still runs; a browser or curl may need to accept the certificate."
fi

echo "==> Ports"

port_is_free() {
    ! lsof -nP -iTCP:"$1" -sTCP:LISTEN >/dev/null 2>&1
}

# Ports written by the other worktrees of this repository, so two worktrees
# never get the same pair even when one of them is not running.
ports_claimed_elsewhere() {
    git worktree list --porcelain | sed -n 's/^worktree //p' | while read -r WORKTREE; do
        if [ "$WORKTREE" != "$REPO_ROOT" ] && [ -f "$WORKTREE/.dev-ports" ]; then
            sed -n 's/^CDB_HTTPS\{0,1\}_PORT=//p' "$WORKTREE/.dev-ports"
        fi
    done
}

# In the main checkout the git directory is the shared one.
if [ "$(git rev-parse --absolute-git-dir)" = "$(cd "$(git rev-parse --git-common-dir)" && pwd -P)" ]; then
    rm -f "$PORTS_FILE"
    echo "Main checkout: http://localhost:$MAIN_HTTP_PORT and https://localhost:$MAIN_HTTPS_PORT"
    exit 0
fi

if [ -f "$PORTS_FILE" ]; then
    echo "Keeping the ports in .dev-ports."
else
    CLAIMED=$(ports_claimed_elsewhere)
    OFFSET=1
    while [ "$OFFSET" -le 100 ]; do
        HTTP_PORT=$((MAIN_HTTP_PORT + OFFSET))
        HTTPS_PORT=$((MAIN_HTTPS_PORT + OFFSET))
        if ! printf '%s\n' "$CLAIMED" | grep -qx -e "$HTTP_PORT" -e "$HTTPS_PORT" \
            && port_is_free "$HTTP_PORT" && port_is_free "$HTTPS_PORT"; then
            printf 'CDB_HTTP_PORT=%s\nCDB_HTTPS_PORT=%s\n' "$HTTP_PORT" "$HTTPS_PORT" > "$PORTS_FILE"
            break
        fi
        OFFSET=$((OFFSET + 1))
    done
    if [ ! -f "$PORTS_FILE" ]; then
        echo "No free port pair found between $((MAIN_HTTP_PORT + 1)) and $((MAIN_HTTP_PORT + 100))."
        exit 1
    fi
fi

HTTP_PORT=$(sed -n 's/^CDB_HTTP_PORT=//p' "$PORTS_FILE")
HTTPS_PORT=$(sed -n 's/^CDB_HTTPS_PORT=//p' "$PORTS_FILE")
echo "This worktree: http://localhost:$HTTP_PORT and https://localhost:$HTTPS_PORT"
