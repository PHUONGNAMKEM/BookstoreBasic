#!/usr/bin/env bash
# =====================================================================
# Bật tự động deploy cho web (chạy 1 lần trên VPS, chạy lại không sao).
# Tạo khoá riêng cho GitHub, chỉ cho khoá đó chạy deploy/auto-deploy.sh, rồi chạy thử.
#
#   bash /root/booksaw-src/deploy/setup-cicd.sh
#
# Thu hồi khoá:  sed -i '/github-actions-booksaw$/d' /root/.ssh/authorized_keys && rm -f /root/.ssh/booksaw_deploy*
# =====================================================================
set -Eeuo pipefail

APP=booksaw
REPO=PHUONGNAMKEM/BookstoreBasic
DOMAIN=bookstorebasic.ifanit.io.vn
KEY=/root/.ssh/${APP}_deploy
AUTH=/root/.ssh/authorized_keys
SCRIPT=/root/$APP-src/deploy/auto-deploy.sh

[ "$(id -u)" -eq 0 ] || { echo "LỖI: Chạy bằng root." >&2; exit 1; }
[ -f "$SCRIPT" ] || { echo "LỖI: Không thấy $SCRIPT. Chạy: git -C /root/$APP-src pull" >&2; exit 1; }

install -d -m 700 /root/.ssh
[ -f "$KEY" ] || ssh-keygen -q -t ed25519 -N '' -C "github-actions-$APP" -f "$KEY"
touch "$AUTH"; chmod 600 "$AUTH"
if ! grep -qF "$(cut -d' ' -f2 "$KEY.pub")" "$AUTH"; then
    [ -z "$(tail -c 1 "$AUTH")" ] || echo >> "$AUTH"    # dòng cuối chưa xuống dòng thì xuống dòng trước
    echo "restrict,command=\"/bin/bash $SCRIPT\" $(cat "$KEY.pub")" >> "$AUTH"
fi

echo "Chạy thử deploy (vài phút)..."
bash "$SCRIPT"

IP=$(getent ahostsv4 "$DOMAIN" | awk 'NR==1{print $1}')
cat <<TXT

XONG phần VPS. Thêm 3 secret ở: https://github.com/$REPO/settings/secrets/actions

  VPS_HOST
$IP

  VPS_KNOWN_HOSTS
$IP $(cut -d' ' -f1,2 /etc/ssh/ssh_host_ed25519_key.pub)

  VPS_SSH_KEY   khoá riêng, KHÔNG in ra đây. Mở PowerShell trên máy Windows, chạy lệnh dưới
                rồi dán (Ctrl+V) thẳng vào GitHub:
ssh root@$IP "cat $KEY" | clip

Vân tay khoá, để so với thông báo trên GitHub Actions:
  $(ssh-keygen -lf "$KEY.pub")
TXT
