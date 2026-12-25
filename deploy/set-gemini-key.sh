#!/usr/bin/env bash
# Bật khung chat: hỏi khoá Gemini, thử khoá với Google, lưu vào file env rồi khởi động lại web.
# Chạy trên VPS: bash /root/booksaw-src/deploy/set-gemini-key.sh
set -euo pipefail
ENV_FILE=/etc/booksaw/booksaw.env
MODEL=gemini-3.5-flash-lite
[ "$(id -u)" -eq 0 ] || { echo "Chạy bằng root."; exit 1; }
[ -f "$ENV_FILE" ] || { echo "Không thấy $ENV_FILE, chạy install.sh trước."; exit 1; }

read -rsp "Dán API key rồi nhấn Enter (chữ không hiện ra là bình thường): " KEY; echo
KEY=$(printf '%s' "$KEY" | tr -d '[:space:]')
[[ "$KEY" =~ ^[A-Za-z0-9._-]{20,}$ ]] || { echo "Khoá không đúng dạng, chưa lưu gì."; exit 1; }

# Đưa khoá qua stdin để không hiện trong danh sách tiến trình
code=$(printf 'header = "x-goog-api-key: %s"\n' "$KEY" | curl -sS -m 30 -o /dev/null -w '%{http_code}' -K - \
    "https://generativelanguage.googleapis.com/v1beta/models/$MODEL" || true)
[ "$code" = 200 ] || { echo "Google không nhận khoá này (mã $code), chưa lưu gì. Khoá vừa tạo thì chờ 1 phút rồi thử lại."; exit 1; }

tmp=$(mktemp "$ENV_FILE.XXXXXX"); trap 'rm -f "$tmp"' EXIT
grep -v '^Gemini__ApiKey=' "$ENV_FILE" > "$tmp" || true
printf 'Gemini__ApiKey=%s\n' "$KEY" >> "$tmp"
chown --reference="$ENV_FILE" "$tmp"; chmod --reference="$ENV_FILE" "$tmp"; mv "$tmp" "$ENV_FILE"
systemctl restart booksaw
for _ in $(seq 1 20); do
    if curl -fsS -m 5 http://127.0.0.1:3004/health >/dev/null 2>&1; then echo "XONG: khung chat đã bật."; exit 0; fi
    sleep 2
done
echo "Web chưa trả lời, xem log: journalctl -u booksaw -n 40 --no-pager"; exit 1
