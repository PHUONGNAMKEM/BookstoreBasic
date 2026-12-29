#!/usr/bin/env bash
# Bật thanh toán VNPAY: hỏi mã website và khoá, thử với VNPAY, lưu vào file env rồi khởi động lại web.
# Chạy trên VPS: bash /root/booksaw-src/deploy/set-vnpay-key.sh
set -euo pipefail
ENV_FILE=/etc/booksaw/booksaw.env
PAY_URL=https://sandbox.vnpayment.vn/paymentv2/vpcpay.html
[ "$(id -u)" -eq 0 ] || { echo "Chạy bằng root."; exit 1; }
[ -f "$ENV_FILE" ] || { echo "Không thấy $ENV_FILE, chạy install.sh trước."; exit 1; }

read -rp "Mã website (vnp_TmnCode, 8 ký tự): " CODE; CODE=$(printf '%s' "$CODE" | tr -d '[:space:]')
[[ "$CODE" =~ ^[A-Za-z0-9]{8}$ ]] || { echo "Mã website không đúng dạng, chưa lưu gì."; exit 1; }
read -rsp "Dán khoá bí mật (vnp_HashSecret) rồi nhấn Enter (chữ không hiện ra là bình thường): " KEY; echo
KEY=$(printf '%s' "$KEY" | tr -d '[:space:]')
[[ "$KEY" =~ ^[A-Za-z0-9]{16,128}$ ]] || { echo "Khoá không đúng dạng, chưa lưu gì."; exit 1; }

# Tạo thử một link thanh toán 10.000đ. VNPAY trả về trang lỗi kèm mã nếu mã website hoặc khoá sai.
now=$(TZ=Asia/Ho_Chi_Minh date +%Y%m%d%H%M%S); end=$(TZ=Asia/Ho_Chi_Minh date -d '+15 minutes' +%Y%m%d%H%M%S)
query="vnp_Amount=1000000&vnp_Command=pay&vnp_CreateDate=$now&vnp_CurrCode=VND&vnp_ExpireDate=$end&vnp_IpAddr=127.0.0.1&vnp_Locale=vn&vnp_OrderInfo=Kiem+tra+ket+noi&vnp_OrderType=other&vnp_ReturnUrl=https%3A%2F%2Fbookstorebasic.ifanit.io.vn%2FPayment%2FVnpayReturn&vnp_TmnCode=$CODE&vnp_TxnRef=0T$(date +%s)&vnp_Version=2.1.0"
# Đưa khoá qua biến môi trường của tiến trình con để không hiện trong danh sách tiến trình
hash=$(KEY="$KEY" QUERY="$query" python3 -c 'import hashlib,hmac,os; print(hmac.new(os.environ["KEY"].encode(), os.environ["QUERY"].encode(), hashlib.sha512).hexdigest())')
page=$(curl -sSL -m 30 -o /dev/null -w '%{url_effective}' "$PAY_URL?$query&vnp_SecureHash=$hash" || true)
case "$page" in
    *Error.html*code=72*) echo "VNPAY không tìm thấy mã website này, chưa lưu gì."; exit 1 ;;
    *Error.html*code=70*) echo "VNPAY báo sai chữ ký: khoá bí mật không khớp với mã website, chưa lưu gì."; exit 1 ;;
    *Error.html*) echo "VNPAY báo lỗi: $page. Chưa lưu gì."; exit 1 ;;
    *vnpayment.vn*) echo "VNPAY đã nhận mã website và khoá." ;;
    *) echo "Không kết nối được tới VNPAY, chưa lưu gì. Thử lại sau."; exit 1 ;;
esac

tmp=$(mktemp "$ENV_FILE.XXXXXX"); trap 'rm -f "$tmp"' EXIT
grep -v -e '^Vnpay__TmnCode=' -e '^Vnpay__HashSecret=' "$ENV_FILE" > "$tmp" || true
printf 'Vnpay__TmnCode=%s\nVnpay__HashSecret=%s\n' "$CODE" "$KEY" >> "$tmp"
chown --reference="$ENV_FILE" "$tmp"; chmod --reference="$ENV_FILE" "$tmp"; mv "$tmp" "$ENV_FILE"
systemctl restart booksaw
for _ in $(seq 1 20); do
    if curl -fsS -m 5 http://127.0.0.1:3004/health >/dev/null 2>&1; then echo "XONG: thanh toán VNPAY đã bật."; exit 0; fi
    sleep 2
done
echo "Web chưa trả lời, xem log: journalctl -u booksaw -n 40 --no-pager"; exit 1
