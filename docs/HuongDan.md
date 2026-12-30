# Hướng dẫn sử dụng Sổ Kế Toán

## Bắt đầu lần đầu
- Sau khi cài đặt, mở phần mềm bằng cách bấm đúp biểu tượng Sổ Kế Toán trên màn hình chính.
1. Mở phần mềm, nhập tên và thông tin đơn vị, bấm Bắt đầu sử dụng.
2. Vào Danh mục, nhập khách hàng, nhà cung cấp, hàng hóa và nhân viên. Nếu đã có sẵn trong Excel, bấm Xuất Excel để lấy tệp mẫu, dán dữ liệu vào rồi bấm Nhập từ Excel.
3. Vào Nhật ký chung, bấm Số dư đầu kỳ và nhập số dư các tài khoản. Tổng Nợ phải bằng tổng Có thì mới lưu được.
- Muốn tập trước, vào Cài đặt, phần Sao lưu, khóa sổ, bấm Mở dữ liệu mẫu. Dữ liệu mẫu tách riêng, không ảnh hưởng dữ liệu thật.

## Nhập số như trong Excel
- Mọi ô số đều nhận công thức, ví dụ =1500000*12 hoặc =(200000+50000)*10%.
- Có thể dùng SUM, ROUND, AVERAGE, MIN, MAX với số, cách nhau bằng dấu chấm phẩy: =SUM(100000;250000).
- Công thức chỉ dùng với số, không dùng địa chỉ ô như A1.
- Dấu chấm là hàng nghìn, dấu phẩy là số lẻ: 1.500.000 và 12,5.
- Sao chép vùng ô từ Excel rồi bấm Ctrl+V để dán vào bảng.
- Phím Tab sang ô bên phải, Enter xuống dòng dưới, Delete xóa nội dung ô, Esc bỏ phần đang gõ.

## Bán hàng
1. Bấm Lập hóa đơn mới, gõ vài chữ trong tên khách hàng để tìm.
2. Chọn mã hàng, nhập số lượng. Tiền hàng và thuế được tính tự động.
3. Bấm Lưu, hoặc Lưu và in để có phiếu PDF.
- Khi khách trả tiền: chọn hóa đơn, bấm Thu tiền.
- Phiếu in ra là chứng từ nội bộ, không thay thế hóa đơn điện tử. Hóa đơn điện tử vẫn phải phát hành qua nhà cung cấp dịch vụ; nhập số hóa đơn đó vào ô Số hóa đơn điện tử.

## Mua hàng và chi phí
- Nhập hóa đơn của nhà cung cấp vào mục Mua hàng, kể cả tiền điện, tiền thuê nhà.
- Cột tài khoản: hàng để bán chọn 156, chi phí văn phòng chọn 6422, chi phí bán hàng chọn 6421, tài sản cố định chọn 2111.
- Nếu tiền thuế trên hóa đơn lệch vài đồng do làm tròn, sửa trực tiếp ở cột Tiền thuế.

## Kho hàng
1. Vào Danh mục, thẻ Kho, thêm từng kho.
2. Ở thẻ Hàng hóa, đánh dấu Theo dõi kho, đơn vị gốc ghi kg, cột Quy đổi ghi Tấn=1000; Bao=50.
3. Vào Kho hàng, bấm Tồn đầu kỳ để nhập số lượng và giá trị đang có ở từng kho.
- Khi lập hóa đơn mua, bán: chọn kho và đơn vị. Đổi từ kg sang Tấn thì đơn giá tự đổi theo. Cột Quy ra kho cho thấy số kg thật sự, hãy nhìn lại trước khi lưu.
- Chuyển kho: nhập số xuất và số thực nhận. Phần thiếu được tính là hao hụt.
- Kiểm kê: nhập số thực đếm, phần mềm tự tính chênh lệch.
- Cuối tháng bấm Tính giá vốn. Phần mềm tính bình quân gia quyền cả tháng và tự lập bút toán. Có hóa đơn nhập trễ thì bấm lại.
- Viết 25,5 tấn bằng dấu phẩy. Viết 25.500 nghĩa là hai mươi lăm nghìn năm trăm.

## Bán hàng bằng ngoại tệ
1. Vào Cài đặt, thẻ Thông tin đơn vị, điền tên, địa chỉ tiếng Anh, tài khoản ngoại tệ và mã SWIFT.
2. Khi lập hóa đơn, chọn Loại tiền (USD, EUR...) và nhập tỷ giá ngày xuất hóa đơn. Thuế suất tự về 0%.
3. Bấm Thông tin xuất khẩu để ghi hợp đồng, cảng, tàu, điều kiện giao hàng. Lưu và in sẽ ra Commercial Invoice tiếng Anh.
- Khách đặt cọc trước: lập phiếu thu bằng USD, để trống ô hóa đơn. Khi lập hóa đơn, bấm Tiền cọc đã nhận và đánh dấu khoản cọc. Phần đã cọc được ghi theo tỷ giá ngày nhận cọc.
- Khi khách trả tiền: chọn hóa đơn, bấm Thu tiền, nhập tỷ giá ngày nhận. Lãi, lỗ tỷ giá tự ghi vào 515 hoặc 635.
- Bán USD cho ngân hàng: lập phiếu chi từ tài khoản 1122, loại tiền USD, tài khoản đối ứng 1121. Tỷ giá xuất tính theo bình quân di động.
- Cuối năm: vào Thu chi, bấm Đánh giá lại ngoại tệ, làm trước khi Kết chuyển cuối năm.
- Công nợ ngoại tệ có từ trước khi dùng phần mềm nhập ở Số dư đầu kỳ. Khi thu các khoản này, hãy ghi bằng bút toán trong Nhật ký chung.
- Hỏi kế toán trưởng công ty dùng tỷ giá nào của ngân hàng, rồi dùng thống nhất.

## Tiền lương
1. Chọn tháng, nhập ngày công, thưởng và khoản trừ khác.
2. Bấm Ghi sổ. Phần mềm tự lập bút toán lương, bảo hiểm và thuế TNCN.
3. Khi trả lương, lập phiếu chi với tài khoản đối ứng 334.
- Khi Nhà nước đổi mức lương hoặc giảm trừ: vào Cài đặt, phần Tham số lương, thuế, thêm mức mới từ ngày áp dụng.

## Việc cuối tháng và cuối năm
- Hàng có theo dõi kho: vào Kho hàng, bấm Tính giá vốn. Hàng không theo dõi kho: tự tính rồi vào Nhật ký chung, Thêm bút toán, chọn mẫu Giá vốn.
- Khấu hao, phân bổ chi phí và khấu trừ thuế GTGT cũng có mẫu sẵn.
- Cuối năm, bấm Kết chuyển cuối năm. Có thể bấm lại nếu số liệu thay đổi.
- Sau khi nộp báo cáo, vào Cài đặt để khóa sổ.

## Báo cáo
- Chọn báo cáo ở bên trái, chọn kỳ ở phía trên. Bấm In / Xem PDF hoặc Xuất Excel. Tệp Excel giữ công thức cộng để kiểm tra.
- Báo cáo dùng để quản lý và đối chiếu. Hãy kiểm tra lại trước khi nộp cơ quan thuế.

## Giữ an toàn dữ liệu
- Phần mềm tự sao lưu mỗi khi đóng, vào thư mục Documents, So Ke Toan, Sao luu.
- Mỗi tuần nên bấm Sao lưu ngay và chép ra USB.
- Đổi máy tính: chép tệp CaiDat-SoKeToan.exe và bản sao lưu sang máy mới, bấm đúp để cài, rồi vào Cài đặt, bấm Khôi phục từ bản sao lưu.
