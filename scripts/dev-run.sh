#!/bin/sh

# Starts the backend in Development on this worktree's ports. Run
# ./scripts/dev-setup.sh first. Extra arguments go to `dotnet run`.
#
# Without .dev-ports (the main checkout) it runs on 5080/7080 with the
# settings in appsettings.Development.json, like the `https` launch profile.
# With .dev-ports it overrides every setting that holds the port.

set -eu

REPO_ROOT=$(git rev-parse --show-toplevel)
PORTS_FILE="$REPO_ROOT/.dev-ports"

read_port() {
    VALUE=$(sed -n "s/^$1=//p" "$PORTS_FILE")
    case "$VALUE" in
        '' | *[!0-9]*)
            echo "$1 in .dev-ports is not a port number. Run ./scripts/dev-setup.sh again." >&2
            exit 1
            ;;
    esac
    echo "$VALUE"
}

HTTP_PORT=5080
HTTPS_PORT=7080

if [ -f "$PORTS_FILE" ]; then
    HTTP_PORT=$(read_port CDB_HTTP_PORT)
    HTTPS_PORT=$(read_port CDB_HTTPS_PORT)

    # Account email links and the development import origins.
    export Application__PublicBaseUrl="https://localhost:$HTTPS_PORT"
    export RecipeImport__AllowedDevelopmentOrigins__0="http://localhost:$HTTP_PORT"
    export RecipeImport__AllowedDevelopmentOrigins__1="https://localhost:$HTTPS_PORT"
fi

# A launch profile would set its own URLs over ASPNETCORE_URLS, so none is used.
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS="https://localhost:$HTTPS_PORT;http://localhost:$HTTP_PORT"

echo "Backend: https://localhost:$HTTPS_PORT (http://localhost:$HTTP_PORT)"

exec dotnet run --project "$REPO_ROOT/CarteDeBucate.Web" --no-launch-profile "$@"
