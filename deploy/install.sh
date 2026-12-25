#!/usr/bin/env bash
# =====================================================================
# Cài và cập nhật Web bán sách trên VPS đã chạy HRM (dùng chung .NET 9, SQL Server, nginx, certbot).
# Chạy lại an toàn: không ghi đè env, không động vào dữ liệu đã có, không sửa app khác.
#
#   Lần đầu:   git clone -b net9 --single-branch --depth 1 https://github.com/PHUONGNAMKEM/BookstoreBasic.git /root/booksaw-src
#              bash /root/booksaw-src/deploy/install.sh
#   Cập nhật:  git -C /root/booksaw-src pull && bash /root/booksaw-src/deploy/install.sh
# =====================================================================
set -Eeuo pipefail
trap 'echo "LỖI ở dòng $LINENO: $BASH_COMMAND" >&2' ERR
step() { printf '\n\033[1;32m==> %s\033[0m\n' "$*"; }
die()  { echo "LỖI: $*" >&2; exit 1; }

APP=booksaw
PROJECT=BookStore
DB_NAME=BookStoreDb
SEED=bookstore.sql.gz
DB_LOGIN=${APP}_app
PORT="${PORT:-3004}"
DOMAIN="${DOMAIN:-bookstorebasic.ifanit.io.vn}"
REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APP_DIR=/opt/$APP
DATA_DIR=/var/lib/$APP
ENV_FILE=/etc/$APP/$APP.env
SQL_DIR=/opt/hrm-sql
CONTAINER=hrm-sqlserver
DOTNET=/usr/share/dotnet/dotnet
NGINX_CONF=/etc/nginx/sites-available/$DOMAIN
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 HOME=/root

[ "$(id -u)" -eq 0 ] || die "Chạy bằng root."
[ -x "$DOTNET" ] || die "Không thấy .NET ở $DOTNET."
[ -f "$SQL_DIR/.env" ] || die "Không thấy $SQL_DIR/.env (SQL Server của HRM)."
for c in docker nginx certbot rsync openssl curl gzip; do command -v "$c" >/dev/null || die "Thiếu $c."; done
if ! systemctl is-active --quiet "$APP" && ss -Htln "sport = :$PORT" | grep -q .; then die "Port $PORT đã có app khác dùng."; fi

step "1/7 Build (app đang chạy chưa bị đụng tới)"
BUILD=$(mktemp -d "/tmp/$APP-build.XXXXXX"); trap 'rm -rf "$BUILD"' EXIT
nice -n 10 "$DOTNET" publish "$REPO_DIR/$PROJECT.csproj" -c Release -o "$BUILD" --nologo -v q -clp:ErrorsOnly
[ -f "$BUILD/$PROJECT.dll" ] || die "Build không ra $PROJECT.dll"

step "2/7 Database $DB_NAME"
SQLCMDPASSWORD=$(sed -n 's/^MSSQL_SA_PASSWORD=//p' "$SQL_DIR/.env" | sed -E "s/^[\"'](.*)[\"']\$/\1/"); export SQLCMDPASSWORD
sql() { docker exec -i -e SQLCMDPASSWORD "$CONTAINER" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -f 65001 "$@"; }
sql -Q "IF DB_ID(N'$DB_NAME') IS NULL BEGIN CREATE DATABASE [$DB_NAME]; ALTER DATABASE [$DB_NAME] SET RECOVERY SIMPLE; END"
tables=$(sql -d "$DB_NAME" -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.tables" | tr -dc 0-9)
if [ "$tables" = 0 ]; then
    tmp=$(mktemp)
    case "$SEED" in *.gz) gzip -dc "$REPO_DIR/database/$SEED" > "$tmp" ;; *) cat "$REPO_DIR/database/$SEED" > "$tmp" ;; esac
    chmod 644 "$tmp"; docker cp "$tmp" "$CONTAINER:/tmp/$APP.sql" >/dev/null; rm -f "$tmp"
    if ! sql -d "$DB_NAME" -i "/tmp/$APP.sql" >/dev/null; then
        # Database này vừa được tạo và chưa có dữ liệu của ai: xoá để lần sau nạp lại từ đầu
        sql -Q "ALTER DATABASE [$DB_NAME] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$DB_NAME]"
        die "Nạp dữ liệu lỗi."
    fi
    docker exec -u 0 "$CONTAINER" rm -f "/tmp/$APP.sql"
    echo "Đã tạo bảng và nạp dữ liệu mẫu."
else
    echo "Đã có $tables bảng, giữ nguyên dữ liệu."
fi
sql -d "$DB_NAME" < "$REPO_DIR/database/updates.sql"

step "3/7 User hệ thống, thư mục, file env"
id "$APP" >/dev/null 2>&1 || useradd --system --user-group --home-dir "$DATA_DIR" --create-home --shell /usr/sbin/nologin "$APP"
install -d -o "$APP" -g "$APP" -m 750 "$DATA_DIR" "$DATA_DIR/keys" "$DATA_DIR/uploads"
install -d -m 755 "/etc/$APP" "$APP_DIR"
if [ ! -f "$ENV_FILE" ]; then
    DB_PASS="Aa1-$(openssl rand -hex 20)"
    sql >/dev/null <<SQL
IF SUSER_ID(N'$DB_LOGIN') IS NULL CREATE LOGIN [$DB_LOGIN] WITH PASSWORD = N'$DB_PASS';
ELSE ALTER LOGIN [$DB_LOGIN] WITH PASSWORD = N'$DB_PASS';
GO
USE [$DB_NAME];
IF USER_ID(N'$DB_LOGIN') IS NULL CREATE USER [$DB_LOGIN] FOR LOGIN [$DB_LOGIN];
ALTER ROLE db_datareader ADD MEMBER [$DB_LOGIN];
ALTER ROLE db_datawriter ADD MEMBER [$DB_LOGIN];
GO
SQL
    (umask 077; cat > "$ENV_FILE" <<ENV
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:$PORT
ConnectionStrings__Default=Server=127.0.0.1,1433;Database=$DB_NAME;User ID=$DB_LOGIN;Password=$DB_PASS;TrustServerCertificate=True;Max Pool Size=30
DataProtection__Path=$DATA_DIR/keys
Uploads__Path=$DATA_DIR/uploads
Admin__Username=quanly
Admin__Password=Ql1$(openssl rand -hex 8)
ENV
    )
    echo "Đã tạo $ENV_FILE"
else
    echo "Giữ nguyên $ENV_FILE"
fi
chown "root:$APP" "$ENV_FILE"; chmod 640 "$ENV_FILE"

step "4/7 Service $APP"
cat > "/etc/systemd/system/$APP.service" <<UNIT
[Unit]
Description=Web bán sách (ASP.NET Core)
Wants=network-online.target
After=network-online.target docker.service

[Service]
Type=simple
User=$APP
Group=$APP
WorkingDirectory=$APP_DIR
ExecStart=$DOTNET $APP_DIR/$PROJECT.dll
EnvironmentFile=$ENV_FILE
Environment=HOME=$DATA_DIR
Environment=DOTNET_gcServer=0
Environment=DOTNET_NOLOGO=1
Restart=always
RestartSec=10
TimeoutStopSec=30
MemoryMax=400M
NoNewPrivileges=true
PrivateTmp=true
ProtectSystem=full
SyslogIdentifier=$APP

[Install]
WantedBy=multi-user.target
UNIT
systemctl daemon-reload; systemctl enable --quiet "$APP"
health() {
    for _ in $(seq 1 30); do
        [ "$(curl -s -o /dev/null -w '%{http_code}' "http://127.0.0.1:$PORT/health" || true)" = 200 ] && return 0
        sleep 2
    done
    return 1
}
had_old=0
if [ -f "$APP_DIR/$PROJECT.dll" ]; then had_old=1; rsync -a --delete "$APP_DIR/" "$APP_DIR.prev/"; fi
rsync -a --delete --chown=root:root --chmod=D755,F644 "$BUILD/" "$APP_DIR/"
systemctl restart "$APP"
if ! health; then
    journalctl -u "$APP" -n 40 --no-pager || true
    if [ "$had_old" = 1 ]; then
        rsync -a --delete "$APP_DIR.prev/" "$APP_DIR/"; systemctl restart "$APP"
        health && die "Bản mới lỗi, đã quay về bản cũ (web vẫn chạy)."
    fi
    die "App không chạy. Xem log phía trên."
fi
echo "App chạy tốt ở 127.0.0.1:$PORT"

step "5/7 Backup hằng ngày, giữ 5 bản"
cat > "$SQL_DIR/backup-$APP.sh" <<BACKUP
#!/usr/bin/env bash
set -euo pipefail
SQLCMDPASSWORD=\$(sed -n 's/^MSSQL_SA_PASSWORD=//p' $SQL_DIR/.env | sed -E "s/^[\"'](.*)[\"']\\\$/\1/"); export SQLCMDPASSWORD
f="${DB_NAME}_\$(date +%Y%m%d_%H%M).bak"
docker exec -e SQLCMDPASSWORD $CONTAINER /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b \\
    -Q "BACKUP DATABASE [$DB_NAME] TO DISK = N'/var/opt/mssql/backups/\$f' WITH INIT, CHECKSUM"
ls -1t $SQL_DIR/backups/${DB_NAME}_*.bak | tail -n +6 | xargs -r rm -f
echo "\$(date '+%F %T') backup OK: \$f"
BACKUP
chmod 700 "$SQL_DIR/backup-$APP.sh"
echo "20 3 * * * root $SQL_DIR/backup-$APP.sh >> /var/log/$APP-backup.log 2>&1" > "/etc/cron.d/$APP-backup"

step "6/7 nginx + HTTPS: $DOMAIN"
nginx -t 2>/dev/null || die "Cấu hình nginx đang lỗi từ trước, chưa động vào. Chạy: nginx -t"
if [ ! -f "$NGINX_CONF" ]; then
    sed -e "s/__APP__/$APP/g" -e "s/__DOMAIN__/$DOMAIN/g" -e "s/__PORT__/$PORT/g" "$REPO_DIR/deploy/nginx.conf" > "$NGINX_CONF"
    ln -sfn "$NGINX_CONF" "/etc/nginx/sites-enabled/$DOMAIN"
    if ! nginx -t; then
        rm -f "/etc/nginx/sites-enabled/$DOMAIN" "$NGINX_CONF"   # trả nginx về như cũ cho app khác
        die "Cấu hình nginx của $DOMAIN lỗi, đã gỡ ra."
    fi
    systemctl reload nginx; sleep 2
fi
if [ ! -d "/etc/letsencrypt/live/$DOMAIN" ]; then
    certbot --nginx -d "$DOMAIN" --redirect --non-interactive --agree-tos --register-unsafely-without-email \
        || die "Chưa xin được HTTPS. Kiểm tra bản ghi A của $DOMAIN (mây xám), rồi chạy lại script này."
    sleep 2
fi

step "7/7 Kiểm tra"
curl -fsS "https://$DOMAIN/health"; echo; free -h | head -2
echo
echo "XONG: https://$DOMAIN"
echo "Tài khoản quản lý: quanly, xem mật khẩu bằng lệnh: grep Admin__Password $ENV_FILE"
echo "Log: journalctl -u $APP -f"
