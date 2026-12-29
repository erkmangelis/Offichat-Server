#!/usr/bin/env bash
# Backs the database up now and then once a day, and deletes copies older than KEEP_DAYS.
set -euo pipefail
trap 'exit 0' TERM INT

while true; do
  target="/backups/offichat-$(date +%Y-%m-%d_%H%M%S).dump"
  # Written under another name first, so that a file called .dump is always complete.
  if pg_dump --format=custom --file="$target.partial"; then
    mv "$target.partial" "$target"
    find /backups -name 'offichat-*.dump' -mtime "+$KEEP_DAYS" -delete
    echo "Saved $target"
  else
    rm -f "$target.partial"
    echo "Backup failed; trying again tomorrow" >&2
  fi
  sleep 86400 &
  wait $!
done
