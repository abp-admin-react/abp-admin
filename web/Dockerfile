FROM node:22-alpine AS build
ENV NODE_OPTIONS=--max-old-space-size=4096
WORKDIR /app

RUN corepack enable

COPY package.json pnpm-lock.yaml .npmrc ./
RUN pnpm install --frozen-lockfile --ignore-scripts

COPY . .
RUN pnpm build

FROM nginx:1.29-alpine
RUN apk upgrade --no-cache -a
RUN rm /etc/nginx/conf.d/default.conf
ENV WEB_PUBLIC_URL=""
COPY nginx-loopback-origin.conf.template /etc/nginx/templates/loopback-origin.conf.template
COPY nginx.conf /etc/nginx/conf.d/admin.conf
COPY nginx-proxy-params.conf /etc/nginx/proxy_params_backend.conf
COPY security-headers.conf /etc/nginx/security-headers.conf
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80
