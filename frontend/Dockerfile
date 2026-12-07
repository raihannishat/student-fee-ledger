FROM node:25-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

# Runs as the non-root "nginx" user and listens on 8080.
FROM nginxinc/nginx-unprivileged:1.27-alpine
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build --chown=nginx:nginx /app/dist /usr/share/nginx/html
COPY --chmod=755 docker-entrypoint.d/40-app-config.sh /docker-entrypoint.d/40-app-config.sh
# config.js is written at start, so the (non-root) server must own the web root.
USER root
RUN chown nginx:nginx /usr/share/nginx/html
USER nginx
ENV API_BASE_URL=http://localhost:8080
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --retries=5 CMD wget -q -O /dev/null http://127.0.0.1:8080/ || exit 1
