# Сборка Angular выполняется в Node.js; исходный код не попадает в runtime-образ.
FROM node:24.24.0-alpine AS build
WORKDIR /app

COPY LocalServiceDesk.Client/package.json ./
RUN npm install --no-audit --no-fund

COPY LocalServiceDesk.Client/ ./
RUN npm run build -- --configuration production

# Nginx раздаёт Angular и проксирует /api на ASP.NET Core внутри Docker-сети.
FROM nginx:1.31-alpine AS final
COPY deploy/nginx/lan.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/LocalServiceDesk.Client/browser/ /usr/share/nginx/html/

EXPOSE 80
