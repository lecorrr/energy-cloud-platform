# The smallest thing that Argo CD can pull from: git's own program behind a web server.
FROM debian:trixie-slim@sha256:faa19aad47c2bab02ff384beff2e98af8a452d6a089015a639b502e123d48979
RUN apt-get update \
    && apt-get install --yes --no-install-recommends git lighttpd \
    && rm -rf /var/lib/apt/lists/* \
    && install --directory --owner www-data /srv/git
COPY lighttpd.conf /etc/lighttpd/lighttpd.conf
COPY start.sh /start.sh
USER 33
VOLUME /srv/git
EXPOSE 8080
CMD ["/start.sh"]
