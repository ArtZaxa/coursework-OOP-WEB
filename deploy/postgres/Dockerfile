FROM postgres:18-alpine

# Скрипт выполняется только при первом создании пустого каталога данных PostgreSQL.
COPY 01-create-app-user.sh /docker-entrypoint-initdb.d/01-create-app-user.sh
RUN chmod 755 /docker-entrypoint-initdb.d/01-create-app-user.sh
