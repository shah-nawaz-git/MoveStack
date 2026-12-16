FROM node:24.21.0-alpine AS build
WORKDIR /src

COPY package.json package-lock.json ./
COPY apps/web/package.json apps/web/package.json
COPY tests/e2e/package.json tests/e2e/package.json
RUN npm ci

COPY apps/web/ apps/web/
RUN npm run build:web

FROM nginxinc/nginx-unprivileged:1.30-alpine
COPY apps/web/nginx/default.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/apps/web/dist /usr/share/nginx/html
EXPOSE 8080
