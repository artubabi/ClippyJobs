# One-off job of docker-compose.yml: creates the local certificate authority and the certificates of the services
FROM alpine:3.22
RUN apk add --no-cache openssl
COPY create-certificates.sh /usr/local/bin/create-certificates
# A clone on Windows can hold the script with CRLF; the container would then end with exit code 255
RUN sed -i 's/\r$//' /usr/local/bin/create-certificates
CMD ["create-certificates"]
