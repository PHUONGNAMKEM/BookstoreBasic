#!/usr/bin/env bash
# =====================================================================
# Tự cập nhật web khi có code mới trên nhánh net9 (GitHub Actions gọi qua SSH,
# khoá deploy bị ép chỉ chạy được file này).
#
#   1. Kéo code mới về (chỉ fast-forward)
#   2. Chạy deploy/install.sh: build, thay app, khởi động lại, kiểm tra, lỗi thì quay về bản cũ
#
# Chạy tay:       bash /root/booksaw-src/deploy/auto-deploy.sh
# Ép chạy lại:    FORCE=1 bash /root/booksaw-src/deploy/auto-deploy.sh
# Log đầy đủ:     /var/log/booksaw-deploy.log (repo public nên log trên GitHub chỉ có tóm tắt)
# =====================================================================
set -Eeuo pipefail

APP=booksaw
BRANCH=net9
REPO_DIR=/root/$APP-src
LOG=/var/log/$APP-deploy.log
REV_FILE=/var/lib/$APP-deploy.rev      # commit đã deploy thành công gần nhất
LOCK=/run/dotnet-web-deploy.lock       # web cà phê và web sách dùng chung, để không build cùng lúc
export HOME=/root
# Không để tiến trình build của .NET ở lại chiếm RAM sau khi xong
export MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false DOTNET_CLI_USE_MSBUILD_SERVER=0

say() { printf '[%s] %s\n' "$(date '+%F %T')" "$*" | tee -a "$LOG"; }
die() { say "LỖI: $*"; exit 1; }

# Cả phần việc nằm trong hàm để bash đọc hết file trước khi git thay chính file này
main() {
    [ "$(id -u)" -eq 0 ] || { echo "LỖI: Cần chạy bằng root." >&2; exit 1; }
    exec 9>"$LOCK"
    flock -w 900 9 || die "Đợi 15 phút mà lần deploy trước chưa xong."
    say "===== Bắt đầu deploy $APP ====="

    cd "$REPO_DIR" || die "Không thấy $REPO_DIR"
    git fetch --quiet origin "$BRANCH" 2>>"$LOG" || die "Không tải được code từ GitHub."
    local old new start
    old=$(git rev-parse --short HEAD)
    new=$(git rev-parse FETCH_HEAD)
    if [ "$new" = "$(cat "$REV_FILE" 2>/dev/null || true)" ] && [ -z "${FORCE:-}" ]; then
        say "Commit ${new:0:7} đã deploy rồi, bỏ qua."
        exit 0
    fi
    git merge --ff-only --quiet "$new" 2>>"$LOG" \
        || die "Không cập nhật được $REPO_DIR: có file sửa tay hoặc lịch sử git bị viết lại. Xem: git -C $REPO_DIR status"
    say "Code: $old -> $(git log -1 --format='%h %s')"

    say "Chạy install.sh"
    start=$(( $(wc -l < "$LOG") + 1 ))
    if bash "$REPO_DIR/deploy/install.sh" >>"$LOG" 2>&1 9>&- </dev/null; then
        git rev-parse HEAD > "$REV_FILE"
        say "===== Deploy THÀNH CÔNG: $(git log -1 --format='%h') ====="
    else
        tail -n "+$start" "$LOG" | grep -E '^LỖI|==>' | tail -n 6 || true
        die "Deploy THẤT BẠI. Chi tiết trên VPS: tail -n 100 $LOG"
    fi
}
main "$@"
exit
