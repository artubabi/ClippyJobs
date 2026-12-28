# ---- build ----
FROM node:24-alpine AS build
WORKDIR /app

# Install dependencies first so the layer is cached between code changes
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npx ng build --configuration production

# ---- runtime ----
FROM nginx:1.29-alpine AS final
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY security-headers.conf content-security-policy.conf /etc/nginx/
COPY --from=build /app/dist/clippy-jobs-app/browser /usr/share/nginx/html
EXPOSE 443 5001 5002
