#!/bin/sh
# Builds the port's libmitsuami (mitsuami's C API with extras and bemtvi's editor) and runs the
# port on it, with its arguments.
set -e
cd "$(dirname "$0")"
cargo build --lib
target=$(cargo metadata --format-version 1 --no-deps | sed -n 's/.*"target_directory":"\([^"]*\)".*/\1/p')
export MITSUAMI_LIBRARY="$target/debug/libmitsuami.so"
[ "$(uname)" = Darwin ] && MITSUAMI_LIBRARY="$target/debug/libmitsuami.dylib"
exec dotnet run --project ../SourceGit.Mitsuami.csproj -- "$@"
