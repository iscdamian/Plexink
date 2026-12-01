# syntax=docker/dockerfile:1
# Builds the PlexInk SPA and serves it with unprivileged nginx on port 8080.
# Behind a package proxy, pass --build-arg NPM_REGISTRY=<registry url>.
# Runs read-only: mount a tmpfs at /tmp (nginx pid + temp paths live there).

FROM node:22-alpine AS build
ARG NPM_REGISTRY=""
WORKDIR /app
COPY package.json package-lock.json ./
RUN if [ -n "$NPM_REGISTRY" ]; then npm config set registry "$NPM_REGISTRY"; fi && \
    npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=5 \
  CMD wget -qO- http://127.0.0.1:8080/healthz >/dev/null || exit 1
