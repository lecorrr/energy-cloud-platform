#!/bin/sh
set -eu
repository=/srv/git/energy-cloud-platform.git
if [ ! -d "$repository" ]; then
    git init --quiet --bare --initial-branch main "$repository"
    # Only this computer can reach the port, so whoever can push is the one who works here.
    git -C "$repository" config http.receivepack true
fi
exec lighttpd -D -f /etc/lighttpd/lighttpd.conf
