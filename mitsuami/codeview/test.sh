#!/bin/sh
# Every automated test of the port: each code view plugin's specs, then the C# views with real
# git and the real editor, on a private Broadway display (GTK's in-memory one), so nothing opens
# on the desktop. Linux, with gtk4-broadwayd.
set -e
cd "$(dirname "$0")"
# The bemtvi checkout the library embeds (`../../../bemtvi`): the plugins use what it adds.
# BEMTVI runs the specs on another checkout.
checkout=${BEMTVI:-../../../bemtvi}
cargo build --manifest-path "$checkout/Cargo.toml" -p bemtvi
bemtvi=$(cargo metadata --manifest-path "$checkout/Cargo.toml" --format-version 1 --no-deps \
  | sed -n 's/.*"target_directory":"\([^"]*\)".*/\1/p')/debug/bemtvi
for plugin in editor/pack/sourcegit/start/*/; do
  "$bemtvi" --test-plugin "$plugin"
done
cargo build --lib
target=$(cargo metadata --format-version 1 --no-deps | sed -n 's/.*"target_directory":"\([^"]*\)".*/\1/p')
dotnet build ../tests/SourceGit.Mitsuami.Tests.csproj -nologo -v quiet
display=:$((90 + $$ % 9))
gtk4-broadwayd "$display" >/dev/null 2>&1 &
broadway=$!
trap 'kill $broadway 2>/dev/null' EXIT
sleep 1
GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" MITSUAMI_LIBRARY="$target/debug/libmitsuami.so" \
  dotnet run --no-build --project ../tests/SourceGit.Mitsuami.Tests.csproj -- "$@"
