# One-off job of docker-compose.yml: creates the local certificate authority and the certificates of the services
FROM alpine:3.22
RUN apk add --no-cache openssl
COPY create-certificates.sh /usr/local/bin/create-certificates
CMD ["create-certificates"]
