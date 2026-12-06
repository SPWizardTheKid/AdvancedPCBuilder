# Frontend image. Build context = the frontend/ folder (see docker-compose.yml):
#   docker build -t advancedpcbuilder-web frontend
# The app has no configuration of its own: it calls the API on the same address (/api), and nginx passes it on.

# ---- Stage 1: type-check and build the static files with Node ----
FROM node:22-alpine AS build
WORKDIR /app

# Package files first: "npm ci" (exact versions from package-lock.json) re-runs only when they change.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

# ---- Stage 2: serve dist/ with nginx (no Node, no source code in the final image) ----
# The nginx project's non-root image: every nginx process runs as user "nginx" (uid 101), like the API image's
# non-root user. Because of that it listens on 8080 instead of 80.
FROM nginxinc/nginx-unprivileged:1.30-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
