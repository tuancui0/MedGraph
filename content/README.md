# Nội dung khởi đầu / Starter content

> **Bản nháp do AI soạn, chưa được người có chuyên môn y duyệt.** AI-written drafts, not medically reviewed.

| Nội dung | Số lượng |
|---|---|
| Bài học điều dưỡng cơ bản (tiếng Việt) | 21 |
| Quan hệ giữa các bài | 16 |
| Bộ câu hỏi ôn tập (15 câu) | 4 |
| Nguồn tham khảo (trang CDC và WHO) | 14 |
| Demo hư cấu, đánh dấu `[DEMO]` | 2 bài, 1 quan hệ, 1 quiz, 1 nguồn giả |

## Bộ demo để thử mọi chức năng

Dữ liệu **hư cấu, không phải y khoa**: 3 chuyên khoa giả, 15 bài, 19 quan hệ, 4 quiz đủ các dạng câu hỏi, **đã xuất bản**.

```powershell
node content/demo.mjs
```

Script hỏi tài khoản Admin, chỉ chạy với địa chỉ trên máy này. Nó tạo một tài khoản duyệt tạm tên
`[DEMO] Duyệt tự động, không phải người thật`, chỉ xuất bản các mục trong `demo-data.mjs` do Admin đó tạo, rồi khóa
tài khoản. Bài demo ghi tên tài khoản này ở dòng "approved by". Tài khoản đã khóa và lịch sử audit vẫn còn trong
database. Không chạy trên hệ thống có người học thật.

## Giải phẫu tim từ Uberon (tiếng Anh)

150 cấu trúc tim và khoảng 200 quan hệ "part of" / "is a", **chờ duyệt**. Tên và định nghĩa được chép nguyên văn,
không dùng AI viết lại; mỗi bài ghi mã Uberon, phiên bản và giấy phép. Tải
[human-view.obo](http://purl.obolibrary.org/obo/uberon/subsets/human-view.obo) (khoảng 12,6 MB; không đưa vào git),
rồi:

```powershell
node content/anatomy.mjs <đường dẫn tới human-view.obo>
```

Nguồn: Uberon, giấy phép [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/), bản
`uberon/releases/2026-11-05`. Uberon là giải phẫu nhiều loài, người duyệt cần kiểm tra từng mục có đúng với người.
Muốn nạp nhiều hơn hoặc ít hơn, sửa `LIMIT` trong `anatomy.mjs`.

## Nạp dữ liệu

Cần Node 22 và stack đang chạy. Tại thư mục gốc của dự án:

```powershell
node content/import.mjs
```

Script hỏi email và mật khẩu của tài khoản Admin. Mọi thứ được tạo qua API và **gửi duyệt**; script không duyệt hay
xuất bản. Chạy lại không tạo trùng. Địa chỉ khác `http://localhost:8080` đặt bằng biến `BASE_URL`.

## Duyệt và xuất bản

1. Người duyệt đăng ký một tài khoản riêng. Admin vào **Users**, đặt vai trò Teacher và quyền **medical reviewer**.
2. Đăng nhập bằng tài khoản đó. Bài học ở **Review queue**: mở bài, **Start review**, đối chiếu với nguồn, **Approve**,
   **Publish**. Nếu sai, trả lại để sửa.
3. **Relationships** (lọc Submitted): duyệt và xuất bản sau khi hai bài liên quan đã xuất bản.
4. Quiz ở **Review queue**: **Approve and publish** sau các bài học.

**Duyệt nhiều mục một lần:** ở **Review queue** bấm **Review in bulk**. Mỗi trang 50 mục, hiện đầy đủ nội dung và
nguồn. Chọn mục đúng, **Approve and publish**, xác nhận đã đọc. Duyệt xong bài học (tab **Lessons**) rồi mới đến
**Relationships**. Mục sai thì bỏ chọn, mở trang riêng để trả lại.

Muốn chỉ xem giao diện sinh viên, duyệt và xuất bản riêng các mục `[DEMO]`.

## Đọc khi chưa duyệt

Admin có thể bật **Show to learners** ở trang **Administration → Overview**. Người đã đăng nhập sẽ thấy mục
**Unreviewed material** (có nút **View as graph**): chỉ đọc, mỗi trang có cảnh báo, không tính tiến độ, không vào thư viện, Knowledge graph hay quiz.
Mặc định tắt; không nên bật cho sinh viên học thật.

## Cần kiểm tra khi duyệt

- Mỗi bài chỉ tóm tắt trang được trích dẫn, đọc ngày 2026-12-01. Mở nguồn và đối chiếu.
- **Chưa đối chiếu quy định của Bộ Y tế Việt Nam** hay quy trình của cơ sở đào tạo; chúng được ưu tiên.
- Nguồn chủ yếu của Hoa Kỳ và WHO. Bài đo huyết áp dựa trên hướng dẫn cho người dân tự đo.
- Phân loại quan hệ và mức chắc chắn `Established` do AI đề xuất.
- Điều khoản sử dụng của trang CDC và WHO **chưa được kiểm tra**; trường giấy phép để trống. Kiểm tra trước khi
  dùng cho mục đích thương mại hoặc đưa vào tính năng AI.
- Chưa có: thân nhiệt, mạch, nhịp thở, SpO₂, dùng thuốc, cấp cứu, chăm sóc vết thương, giải phẫu, sinh lý. Đây là
  bộ khởi đầu, không phải chương trình đầy đủ.
