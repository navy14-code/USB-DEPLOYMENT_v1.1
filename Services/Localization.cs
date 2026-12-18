using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace USBDeploy.Services
{
    public static class L
    {
        private const string RegKeyPath = @"Software\USBDeploy";
        private const string RegValName = "Language";

        public static string Current { get; private set; }

        public static bool IsEn
        {
            get { return string.Equals(Current, "en", StringComparison.OrdinalIgnoreCase); }
        }

        static L()
        {
            Current = "vi";
        }

        public static void SetLanguage(string lang, bool persist = false)
        {
            Current = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
            if (persist) SavePreference(Current);
        }

        public static void InitLanguage(string[] args)
        {
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--lang=en", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--en", StringComparison.OrdinalIgnoreCase))
                    {
                        Current = "en";
                        return;
                    }
                    if (string.Equals(a, "--lang=vi", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--vi", StringComparison.OrdinalIgnoreCase))
                    {
                        Current = "vi";
                        return;
                    }
                    if (string.Equals(a, "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        SetLanguage(args[i + 1], false);
                        return;
                    }
                }
            }

            try
            {
                using (var rk = Registry.CurrentUser.OpenSubKey(RegKeyPath, false))
                {
                    if (rk != null)
                    {
                        string saved = rk.GetValue(RegValName) as string;
                        if (string.Equals(saved, "en", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(saved, "vi", StringComparison.OrdinalIgnoreCase))
                        {
                            Current = saved.ToLowerInvariant();
                            return;
                        }
                    }
                }
            }
            catch { }

            Current = "vi";
        }

        public static void SavePreference(string lang)
        {
            try
            {
                using (var rk = Registry.CurrentUser.CreateSubKey(RegKeyPath))
                {
                    if (rk != null)
                        rk.SetValue(RegValName, string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi", RegistryValueKind.String);
                }
            }
            catch { }
        }

        public static string Pick(string vi, string en)
        {
            return IsEn ? en : vi;
        }

        public static string T(string key)
        {
            return T(key, IsEn);
        }

        public static string T(string key, bool isEn)
        {
            var dict = isEn ? EnStrings : ViStrings;
            string val;
            if (dict.TryGetValue(key, out val)) return val;
            if (ViStrings.TryGetValue(key, out val)) return val;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(T(key, IsEn), args);
        }

        public static string F(string key, bool isEn, params object[] args)
        {
            return string.Format(T(key, isEn), args);
        }

        public static string StatusLabel(string code)
        {
            switch (code)
            {
                case "PENDING": return T("st.pending");
                case "INSTALLING": return T("st.installing");
                case "SUCCESS": return T("st.success");
                case "SKIPPED": return T("st.skipped");
                case "FAILED": return T("st.failed");
                case "ERROR": return T("st.error");
                default: return code ?? "";
            }
        }

        private static readonly Dictionary<string, string> ViStrings = new Dictionary<string, string>
        {
            { "app.title", "USB Deployment" },

            // Program errors
            { "err.no_setup_dir", "Không tìm thấy thư mục SETUP nằm cạnh usb.exe:\n{0}" },
            { "err.no_manifest", "Không đọc được danh sách cấu hình mặc định trong usb.exe." },
            { "err.no_config", "Không đọc được danh sách phần mềm cần cài (SetupConfig.json)." },

            // License Activation (Full English, concise)
            { "lic.win_title", "License Activation" },
            { "lic.hdr_title", "Activate USB" },
            { "lic.hdr_sub", "Offline device license" },
            { "lic.step1_lbl", "USB ID" },
            { "lic.btn_copy", "Copy" },
            { "lic.src_hint", "{0}" },
            { "lic.src_hw", "Hardware" },
            { "lic.src_vol", "Drive Serial" },
            { "lic.step2_lbl", "License Key" },
            { "lic.key_ph", "YYYYMMDD-XXXX-XXXX" },
            { "lic.save_hint", "Saved locally to license.key on this USB." },
            { "lic.btn_activate", "Activate" },
            { "lic.btn_exit", "Exit" },
            { "lic.status_none", "Offline • Key required" },
            { "lic.status_cloned", "Mismatch • Key from another USB" },
            { "lic.status_expired", "Expired • Renewal required" },
            { "lic.msg_copied", "Copied {0}" },
            { "lic.err_empty", "Enter a license key." },
            { "lic.err_format", "Invalid key format (YYYYMMDD-XXXX-XXXX)." },
            { "lic.err_invalid", "Invalid key for {0}." },
            { "lic.err_cloned", "Key mismatch for {0}. Enter a valid key." },
            { "lic.err_expired", "License expired on {0}." },
            { "lic.err_save", "Cannot save key to {0} (read-only?)" },
            { "lic.ok_msg", "Activated • Valid until {1}" },
            { "lic.exp_forever", "Lifetime" },
            { "lic.err_stage2", "Invalid setup session. Launch from a licensed USB." },

            // Verification / Copy / Sysprep
            { "ver.missing_chrome", "Thiếu bộ cài Chrome trong {0}" },
            { "ver.missing_fonts_dir", "Thiếu thư mục font: {0}" },
            { "ver.no_fonts", "Không có tệp font nào trong: {0}" },
            { "ver.missing_file", "Thiếu tệp '{0}' cho mục '{1}' trong {2}" },
            { "copy.robocopy_err", "Robocopy lỗi (ExitCode={0}) khi sao chép: {1}" },
            { "copy.step_item", "Đang sao chép: {0}" },
            { "copy.step_verify", "Đang kiểm tra tính toàn vẹn tệp..." },
            { "copy.missing_temp", "Thiếu tệp hệ thống sau khi sao chép sang C:\\SetupTemp." },
            { "sys.step_oobe", "Đang nạp cấu hình tự động bỏ qua Windows OOBE..." },
            { "sys.no_unattend", "Không tìm thấy tệp unattend.xml trong gói thực thi." },
            { "sys.write_fail", "Không thể ghi tệp cấu hình Sysprep. Vui lòng kiểm tra quyền Administrator." },
            { "sys.step_reboot", "Đang tạm tắt kết nối mạng & khởi chạy Sysprep..." },

            // Scanner
            { "scan.inno", "Inno Setup (Cài tự động)" },
            { "scan.nsis", "NSIS (Cài tự động)" },
            { "scan.manual", "Có thể cần thao tác tay" },
            { "scan.font_desc", "Tự phát hiện • {0} font chữ (.ttf/.otf)" },
            { "scan.msi_single", "Tự phát hiện • Gói MSI (Cài tự động)" },
            { "scan.msi_multi", "Tự phát hiện • {0} phiên bản MSI" },
            { "scan.auto_prefix", "Tự phát hiện • {0}" },
            { "scan.exe_multi", "Tự phát hiện • {0} phiên bản" },
            { "sysprep.desc", "Bỏ qua màn hình cài đặt Windows ban đầu & tự cài sau khởi động lại" },

            // SelectionForm
            { "sel.title", "Cài đặt phần mềm" },
            { "sel.subtitle", "Chọn phần mềm & tùy chọn triển khai" },
            { "sel.search_placeholder", "Tìm kiếm phần mềm..." },
            { "sel.btn_all", "Chọn hết ứng dụng" },
            { "sel.tip_all", "Chỉ chọn toàn bộ danh sách phần mềm (không tích Tùy chọn hệ thống)" },
            { "sel.btn_clear", "Bỏ chọn" },
            { "sel.hdr_apps", "PHẦN MỀM" },
            { "sel.hdr_sys", "TÙY CHỌN HỆ THỐNG" },
            { "sel.empty", "Không tìm thấy mục nào phù hợp." },
            { "sel.btn_start", "Bắt đầu cài" },
            { "sel.btn_sysprep", "Sysprep & Khởi động lại" },
            { "sel.sysprep_confirm_title", "Xác nhận chạy Sysprep & Khởi động lại" },
            { "sel.sysprep_confirm_msg", "Bạn đã chọn 'Bypass Windows (OOBE)'. Máy tính sẽ chạy Sysprep và tự động khởi động lại ngay để vào bước tự cài.\n\nBạn có chắc chắn muốn tiếp tục?" },
            { "sel.btn_cancel", "Hủy" },
            { "sel.none_selected", "Vui lòng chọn ít nhất 1 mục" },
            { "sel.summary", "Đã chọn: {0} PM • {1} tùy chọn" },
            { "sel.btn_printer", "Cài đặt máy in" },
            { "sel.lic_lifetime", "Vĩnh viễn" },
            { "sel.lic_days", "Còn {0} ngày" },
            { "sel.lic_today_renew", "Hết hạn hôm nay • Gia hạn" },
            { "sel.lic_soon_renew", "Còn {0} ngày • Gia hạn" },
            { "sel.lic_tip_lifetime", "Bản quyền: Vĩnh viễn • ID: {0}\nBấm để xem hoặc đổi mã" },
            { "sel.lic_tip_days", "HSD: {0} (còn {1} ngày) • ID: {2}\nBấm để gia hạn hoặc đổi mã" },

            // PrinterForm & PrinterService
            { "prt.opt_name", "Cài đặt máy in" },
            { "res.foot_printer_wait", "Chờ cài đặt máy in • C:\\SetupReport.txt" },
            { "prt.win_title", "USB Deployment — Cài đặt máy in" },
            { "prt.hdr_title", "Cài đặt & In thử Máy in" },
            { "prt.hdr_sub", "Tự động nhận diện mã máy, hỗ trợ tải driver & in trang kiểm tra" },
            { "prt.tab_usb", "Máy in USB" },
            { "prt.tab_lan", "Máy in Mạng LAN" },
            { "prt.lan_s1_t", "1. Kết nối" },
            { "prt.lan_s1_s", "Mạng LAN" },
            { "prt.lan_s3_t", "3. Cài Driver" },
            { "prt.lan_s3_s", "Tự động" },
            { "prt.lan_ip_lbl", "IP:" },
            { "prt.lan_ip_ph", "Ví dụ: 192.168.1.200" },
            { "prt.lan_test_ip", "Kiểm tra IP" },
            { "prt.lan_scan_btn", "Tìm lại LAN" },
            { "prt.lan_scanning", "Đang tìm máy in trong mạng LAN..." },
            { "prt.lan_none", "Chưa tìm thấy máy in mạng LAN" },
            { "prt.lan_none_sub", "Bấm Tìm lại LAN để quét mạng nội bộ hoặc nhập trực tiếp IP máy in ở trên." },
            { "prt.lan_offline_tag", "Không kết nối" },
            { "prt.lan_offline_sub", "Không kết nối được tới {0}. Kiểm tra lại IP, dây mạng hoặc nguồn máy in." },
            { "prt.lan_nosnmp_name", "Máy in tại {0}" },
            { "prt.lan_nosnmp_sub", "Đã kết nối được máy in nhưng chưa đọc được tên. Hãy nhập tên máy in bên dưới." },
            { "prt.lan_found_sub", "Đã tìm thấy máy in trong mạng ({0}). Cần cài driver để sử dụng." },
            { "prt.lan_ready_sub", "Máy in '{0}' ({1}) đã sẵn sàng. Có thể đặt mặc định & in thử ngay." },
            { "prt.lan_foot_subnet", "Mạng: {0}.0/24 • Theo dõi: {1}" },
            { "prt.lan_step_port", "Đang tạo cổng kết nối mạng ({0})..." },
            { "prt.lan_step_bind", "Đang gắn driver vào máy in ({0})..." },
            { "prt.lan_err_ip", "Địa chỉ IP không hợp lệ. Vui lòng nhập đúng IPv4/IPv6 (ví dụ 192.168.1.200)." },
            { "prt.lan_err_port", "Không tạo được cổng kết nối cho {0}: {1}" },
            { "prt.lan_err_queue", "Đã chạy bộ cài nhưng chưa thấy máy in cho {0}. Hãy kiểm tra lại trình cài đặt của hãng hoặc thử lại." },
            { "prt.lan_item_unknown", "(Đã kết nối — chưa rõ tên)" },
            { "prt.lan_item_installed", "Đã cài" },
            { "prt.s1_t", "1. Kết nối" },
            { "prt.s1_s", "Cắm cáp USB" },
            { "prt.s2_t", "2. Kiểm tra" },
            { "prt.s2_s", "Trạng thái" },
            { "prt.s3_t", "3. Cài Driver" },
            { "prt.s3_s", "Tự động" },
            { "prt.s4_t", "4. In thử" },
            { "prt.s4_s", "Hoàn tất" },
            { "prt.rescan", "Tìm lại USB" },
            { "prt.close", "Đóng" },
            { "prt.foot_watch", "Thư mục theo dõi: {0}" },
            { "prt.foot_done", "Hoàn tất nghiệm thu • Đã đặt làm máy in mặc định" },
            { "prt.foot_idle", "Đang chờ thiết bị máy in USB..." },
            { "prt.foot_installing", "Vui lòng giữ cáp USB máy in kết nối..." },
            { "prt.tag_none", "Chưa cắm máy" },
            { "prt.tag_unknown", "Không đọc được mã" },
            { "prt.tag_nodriver", "Chưa có Driver" },
            { "prt.tag_basic", "Driver cơ bản Win" },
            { "prt.tag_ready", "Đã có Driver" },
            { "prt.tag_installing", "Đang xử lý..." },
            { "prt.tag_done", "Đã cài & Mặc định" },
            { "prt.dev_none", "Chưa phát hiện máy in USB" },
            { "prt.dev_none_sub", "Hãy cắm cáp USB máy in và bật nguồn, hoặc nhập tên máy in bên dưới để tải sẵn driver." },
            { "prt.dev_unknown", "USB Printing Support (Không rõ mã)" },
            { "prt.dev_unknown_sub", "Windows chỉ nhận cổng in chung mà không đọc được mã máy cụ thể (thường gặp ở máy cũ / cáp chuyển)." },
            { "prt.dev_nodriver_sub", "Đã nhận diện mã máy qua USB nhưng Windows chưa có hàng đợi in phù hợp." },
            { "prt.dev_basic_sub", "Windows đang dùng '{0}'. Nên in thử kiểm tra hoặc tải bản full từ hãng nếu thiếu tính năng." },
            { "prt.dev_ready_sub", "Đã có driver '{0}' trên cổng {1}. Có thể đặt mặc định và in thử ngay." },
            { "prt.dev_done_sub", "Máy in '{0}' đã sẵn sàng trên {1} và đã gửi lệnh in trang thử nghiệm." },
            { "prt.act_wait_title", "Tìm kiếm & tải driver" },
            { "prt.act_wait_desc", "Cắm máy in để tự nhận diện, hoặc nhập tên máy bên dưới." },
            { "prt.act_ready_title", "Đã có sẵn driver trên Windows" },
            { "prt.act_ready_desc", "Có thể in thử ngay, hoặc tải bộ driver đầy đủ từ hãng." },
            { "prt.act_manual_title", "Tìm kiếm & tải driver" },
            { "prt.act_manual_desc", "Không đọc được mã tự động — vui lòng nhập tên in trên máy." },
            { "prt.act_dl_title", "Tìm kiếm & tải driver" },
            { "prt.act_dl_desc", "Nhấn Tìm kiếm để tải driver, phần mềm sẽ tự cài khi tải xong." },
            { "prt.act_watch_title", "Đang chờ bạn tải driver từ trình duyệt..." },
            { "prt.act_watch_desc", "Hãy tải driver về máy — công cụ sẽ tự nhận từ Downloads hoặc bạn chọn tệp có sẵn." },
            { "prt.act_inst_title", "Đang tự động cài đặt & nghiệm thu..." },
            { "prt.act_done_title", "Hoàn tất cài đặt & Đã gửi lệnh in thử!" },
            { "prt.act_done_desc", "Đã đặt '{0}' làm máy in mặc định và gửi Windows Test Page. Hãy kiểm tra bản in trước khi bàn giao." },
            { "prt.act_err_title", "Chưa hoàn tất cài đặt máy in" },
            { "prt.model_lbl", "Mã máy in" },
            { "prt.model_lbl_warn", "Mã máy in (nhập theo nhãn trên máy)" },
            { "prt.model_ph", "Ví dụ: Canon LBP 2900, HP LaserJet 1020..." },
            { "prt.model_hint_auto", "" },
            { "prt.model_hint_manual", "" },
            { "prt.model_hint_idle", "" },
            { "prt.btn_search", "Tìm & Tải Driver" },
            { "prt.btn_reopen_web", "Mở lại trang tải" },
            { "prt.btn_pick_file", "Chọn tệp cài..." },
            { "prt.ms_alt_prefix", "Trang hãng không vào được? " },
            { "prt.ms_alt_link", "Tải từ kho Microsoft (không bị chặn)" },
            { "prt.ms_watch_tip", "Chọn dòng 'Drivers (Printers)' + 'Windows 10 and later' mới nhất rồi bấm Download. Tải xong phần mềm sẽ tự cài." },
            { "prt.btn_test_now", "Đặt mặc định & In thử" },
            { "prt.btn_search_other", "Tìm driver" },
            { "prt.btn_print_again", "In lại trang thử" },
            { "prt.btn_cancel_watch", "Dừng chờ" },
            { "prt.select_device", "Thiết bị USB:" },
            { "prt.err_no_internet", "Không có kết nối Internet để mở trang tải driver. Bạn vẫn có thể chọn file có sẵn trên máy." },
            { "prt.err_no_extract_tool", "Không thể tự giải nén tệp {0}. Vui lòng cài WinRAR hoặc giải nén thủ công rồi chọn file .exe/.inf." },
            { "prt.err_no_setup_or_inf", "Không tìm thấy file cài đặt (.exe/.msi) hoặc tệp driver (.inf) trong gói tải về." },
            { "prt.err_install_code", "Trình cài đặt kết thúc với mã lỗi {0}." },
            { "prt.err_inf_failed", "Không thể tự động nạp driver máy in (.inf)." },
            { "prt.err_no_queue", "Đã chạy bộ cài xong nhưng chưa thấy máy in trên cổng USB. Hãy kiểm tra cáp/nguồn máy in rồi bấm Quét lại." },
            { "prt.err_print_cmd", "Không thể đặt mặc định hoặc gửi lệnh in thử (ExitCode={0})." },
            { "prt.step_wait_file", "Phát hiện file mới: {0} (đang chờ tải xong)..." },
            { "prt.step_extracting", "Đang giải nén gói driver: {0}..." },
            { "prt.step_running_exe", "Đang chạy trình cài đặt: {0} (làm theo hướng dẫn nếu hiện cửa sổ)..." },
            { "prt.step_running_inf", "Đang tự động cài driver (.inf) vào hệ thống..." },
            { "prt.step_wait_usb", "Đang kiểm tra kết nối máy in trên cổng USB..." },
            { "prt.step_printing", "Đang đặt '{0}' làm mặc định & in trang thử..." },
            { "prt.file_filter", "Bộ cài Driver (*.cab;*.exe;*.msi;*.zip;*.rar;*.7z;*.inf)|*.cab;*.exe;*.msi;*.zip;*.rar;*.7z;*.inf" },

            // ProgressForm (Sysprep + Stage 1)
            { "prg.close", "Đóng" },
            { "prg.sys_title", "Đang thiết lập tự động cho Windows..." },
            { "prg.sys_sub", "Hệ thống sẽ tự động khởi động lại sau khi hoàn tất thiết lập." },
            { "prg.sys_step_init", "Đang kiểm tra tính toàn vẹn bộ cài trên USB..." },
            { "prg.sys_foot", "Vui lòng không rút USB..." },
            { "prg.sys_ok_title", "Hoàn tất thiết lập! Đang khởi động lại..." },
            { "prg.sys_ok_step", "Giữ nguyên USB để tự động cài đặt sau khi khởi động lại." },
            { "prg.sys_ok_foot", "Đang khởi động lại Windows..." },
            { "prg.sys_err_title", "Không thể thiết lập cấu hình Windows" },
            { "prg.sys_err_step", "Quá trình thiết lập tự động đã được hủy an toàn." },
            { "prg.sys_err_foot", "Vui lòng kiểm tra lại tệp nguồn trên USB." },

            { "prg.s1_title", "Đang sao chép dữ liệu..." },
            { "prg.s1_sub", "Vui lòng giữ nguyên USB cho đến khi hoàn tất." },
            { "prg.s1_step_init", "Đang chuẩn bị sao chép vào C:\\SetupTemp..." },
            { "prg.s1_foot_init", "Đang xử lý..." },
            { "prg.s1_ok_title", "Hoàn tất sao chép! Có thể rút USB" },
            { "prg.s1_ok_sub", "Bạn có thể rút USB ra ngay để dùng cho máy khác. Quá trình cài đặt vẫn tiếp tục." },
            { "prg.s1_ok_step", "Trạng thái: Đã sẵn sàng — Có thể rút USB an toàn" },
            { "prg.s1_countdown", "Tự động đóng sau {0} giây (hoặc khi bạn rút USB)" },
            { "prg.s1_err_title", "Sao chép dữ liệu thất bại" },
            { "prg.s1_err_step", "Vui lòng kiểm tra kết nối USB hoặc dung lượng ổ đĩa." },
            { "prg.s1_err_foot", "Không thể tiếp tục triển khai." },

            // DeployResultForm (Stage 2)
            { "res.title_run", "Đang cài đặt phần mềm..." },
            { "res.sub_run", "Vui lòng không tắt máy trong quá trình cài đặt" },
            { "res.col_item", "Hạng mục" },
            { "res.col_status", "Trạng thái" },
            { "res.col_detail", "Chi tiết" },
            { "res.foot_init", "Đang khởi tạo..." },
            { "res.foot_proc", "Đang xử lý {0} mục..." },
            { "res.title_ok", "Hoàn tất cài đặt" },
            { "res.sub_ok", "Đã cài xong: {0} • Có sẵn: {1} • Không lỗi" },
            { "res.btn_close_now", "Đóng ngay" },
            { "res.foot_autoclose", "Tự động đóng sau {0} giây • C:\\SetupReport.txt" },
            { "res.title_warn", "Hoàn tất (có mục chưa thành công)" },
            { "res.sub_warn", "Có {0} mục gặp lỗi. Đã giữ lại tệp cài đặt ở C:\\SetupTemp để thử lại." },
            { "res.foot_warn", "{0} đạt • {1} lỗi" },
            { "res.btn_retry", "Thử lại mục lỗi" },
            { "res.btn_opendir", "Mở thư mục cài" },
            { "res.btn_open_report", "Xem báo cáo" },
            { "res.btn_close", "Đóng" },
            { "res.confirm_clean_title", "Dọn dẹp tệp tạm" },
            { "res.confirm_clean_msg", "Vẫn còn {0} mục chưa cài xong.\nBạn có muốn dọn dẹp tệp cài đặt tạm trong C:\\SetupTemp trước khi đóng không?" },
            { "res.log_start", "Bắt đầu cài đặt từ {0}" },
            { "res.log_noconfig", "Không đọc được tệp cấu hình SetupConfig.json." },
            { "res.log_manual", "  -> Tệp cài tay: {0}" },
            { "res.log_retry", "Người dùng chọn thử lại {0} mục lỗi..." },

            // Status labels
            { "st.pending", "Đang chờ" },
            { "st.installing", "Đang cài..." },
            { "st.success", "Thành công" },
            { "st.skipped", "Đã có sẵn" },
            { "st.failed", "Thất bại" },
            { "st.error", "Lỗi" },

            // FontInstaller
            { "fnt.no_dir", "Không tìm thấy thư mục font" },
            { "fnt.no_files", "Không có tệp font hợp lệ" },
            { "fnt.progress", "Đang cài {0} / {1} font..." },
            { "fnt.fail", "Đã cài {0}, có sẵn {1}, lỗi {2} font" },
            { "fnt.existed", "Đã có sẵn toàn bộ {0} font" },
            { "fnt.ok", "Đã cài {0} font mới ({1} có sẵn)" },

            // AppInstaller
            { "inst.log_proc", "Đang xử lý: {0}..." },
            { "inst.running", "Đang thực thi..." },
            { "inst.skipped", "Đã có sẵn trên máy (Bỏ qua)" },
            { "inst.no_exe", "Không tìm thấy tệp cài đặt" },
            { "inst.fail_code", "Cài đặt thất bại (Mã lỗi {0})" },
            { "inst.not_found_after", "Không tìm thấy phần mềm sau khi cài" },
            { "inst.postcopy_fail", "Không chép được tệp bản quyền (rarreg.key)" },
            { "inst.ok", "Cài đặt thành công" },
            { "inst.chr_no_exe", "Không tìm thấy bộ cài Chrome" },
            { "inst.chr_net_log", "Đang kiểm tra kết nối Internet (tối đa 30 giây)..." },
            { "inst.chr_net_ui", "Đang kiểm tra kết nối Internet..." },
            { "inst.chr_no_net", "Không có kết nối Internet (đã thử 30 giây)" },
            { "inst.chr_dl_1", "Đang tải & cài đặt Chrome..." },
            { "inst.chr_dl_2", "Đang thử tải lại lần 2..." },
            { "inst.chr_retry_log", "Cài Chrome chưa thành công, thử tải lại lần 2..." },
            { "inst.chr_fail_code", "Cài Chrome thất bại (Mã lỗi {0})" },
            { "inst.chr_not_found", "Không tìm thấy Chrome sau khi cài" },
            { "inst.uni_no_exe", "Không tìm thấy UniKeyNT.exe" },
            { "inst.uni_copy_fail", "Không chép được UniKey vào {0}" },
            { "inst.uni_ok", "Đã tạo lối tắt Desktop & khởi động cùng Windows" },
            { "inst.uni_lnk_fail", "Không tạo được lối tắt UniKey ngoài Desktop" },
            { "inst.twk_ok", "Đã tắt Sleep AC & bật biểu tượng This PC" },
            { "inst.twk_fail", "Chưa áp dụng đầy đủ thiết lập hệ thống" },
            { "inst.twk_loc_ok", "Đã đặt múi giờ UTC+7 & định dạng dd/MM/yyyy" },
            { "inst.twk_loc_fail", "Không đặt được múi giờ UTC+7 (ExitCode={0})" },
            { "inst.twk_wu_paused", "Đã tạm hoãn Windows Update 35 ngày" },
            { "inst.twk_wu_enabled", "Đã bật lại Windows Update tự động" },
            { "inst.twk_wu_fail", "Không cấu hình được Windows Update: {0}" },
            { "inst.twk_sc_ok", "Đã tạo {0} lối tắt Desktop ({1})" },
            { "inst.twk_sc_none", "Không tìm thấy Chrome/Office/Foxit để tạo lối tắt" },
            { "inst.twk_def_ok", "Đã nạp cấu hình mặc định (DISM): {0}" },
            { "inst.twk_def_none", "Chưa cài Chrome hoặc Foxit để đặt mặc định" },
            { "inst.twk_def_fail", "Nạp cấu hình mặc định thất bại (ExitCode={0})" },
            { "inst.oem_ing", "Đang gỡ bỏ Office cài sẵn..." },
            { "inst.oem_left", "Còn sót tệp Office: {0}" },
            { "inst.oem_ok", "Đã gỡ sạch Office cài sẵn" },
            { "inst.off_no_exe", "Không tìm thấy tệp Office setup.exe" },
            { "inst.off_log", "Đang cài đặt Office 2016 Pro (không giới hạn thời gian)..." },
            { "inst.off_ui", "Đang cài Office 2016 (có thể mất vài phút)..." },
            { "inst.off_fail_code", "Cài Office thất bại (Mã lỗi {0})" },
            { "inst.off_no_word", "Không tìm thấy Word sau khi cài" },
            { "inst.off_ok", "Cài đặt Office 2016 thành công" },
            { "inst.msi_no_exe", "Không tìm thấy tệp MSI" },
            { "inst.msi_ok", "Cài đặt gói MSI thành công" },
            { "inst.msi_fail_code", "Cài đặt MSI thất bại (Mã lỗi {0})" },
            { "inst.exception", "Lỗi ngoại lệ: {0}" },

            // Report
            { "rpt.title", "BÁO CÁO KẾT QUẢ TRIỂN KHAI - {0}" },
            { "rpt.manual", "          -> Tự cài lại: {0}" },
            { "rpt.summary", "Tổng kết: {0} thành công | {1} đã có sẵn | {2} thất bại | {3} lỗi" },
            { "rpt.log", "Nhật ký chi tiết: {0}" }
        };

        private static readonly Dictionary<string, string> EnStrings = new Dictionary<string, string>
        {
            { "app.title", "USB Deployment" },

            // Program errors
            { "err.no_setup_dir", "SETUP folder not found next to usb.exe:\n{0}" },
            { "err.no_manifest", "Failed to load the embedded application manifest in usb.exe." },
            { "err.no_config", "Failed to load the installation configuration (SetupConfig.json)." },

            // License Activation (Full English, concise)
            { "lic.win_title", "License Activation" },
            { "lic.hdr_title", "Activate USB" },
            { "lic.hdr_sub", "Offline device license" },
            { "lic.step1_lbl", "USB ID" },
            { "lic.btn_copy", "Copy" },
            { "lic.src_hint", "{0}" },
            { "lic.src_hw", "Hardware" },
            { "lic.src_vol", "Drive Serial" },
            { "lic.step2_lbl", "License Key" },
            { "lic.key_ph", "YYYYMMDD-XXXX-XXXX" },
            { "lic.save_hint", "Saved locally to license.key on this USB." },
            { "lic.btn_activate", "Activate" },
            { "lic.btn_exit", "Exit" },
            { "lic.status_none", "Offline • Key required" },
            { "lic.status_cloned", "Mismatch • Key from another USB" },
            { "lic.status_expired", "Expired • Renewal required" },
            { "lic.msg_copied", "Copied {0}" },
            { "lic.err_empty", "Enter a license key." },
            { "lic.err_format", "Invalid key format (YYYYMMDD-XXXX-XXXX)." },
            { "lic.err_invalid", "Invalid key for {0}." },
            { "lic.err_cloned", "Key mismatch for {0}. Enter a valid key." },
            { "lic.err_expired", "License expired on {0}." },
            { "lic.err_save", "Cannot save key to {0} (read-only?)" },
            { "lic.ok_msg", "Activated • Valid until {1}" },
            { "lic.exp_forever", "Lifetime" },
            { "lic.err_stage2", "Invalid setup session. Launch from a licensed USB." },

            // Verification / Copy / Sysprep
            { "ver.missing_chrome", "Chrome installer not found in {0}" },
            { "ver.missing_fonts_dir", "Fonts folder not found: {0}" },
            { "ver.no_fonts", "No font files found in: {0}" },
            { "ver.missing_file", "Missing file '{0}' for '{1}' in {2}" },
            { "copy.robocopy_err", "Robocopy failed (ExitCode={0}) while copying: {1}" },
            { "copy.step_item", "Copying: {0}" },
            { "copy.step_verify", "Verifying file integrity..." },
            { "copy.missing_temp", "Required system files are missing after copying to C:\\SetupTemp." },
            { "sys.step_oobe", "Applying Windows OOBE bypass configuration..." },
            { "sys.no_unattend", "Embedded unattend.xml resource was not found." },
            { "sys.write_fail", "Failed to write Sysprep answer file. Please verify Administrator privileges." },
            { "sys.step_reboot", "Disabling network adapters & launching Sysprep..." },

            // Scanner
            { "scan.inno", "Inno Setup (Silent install)" },
            { "scan.nsis", "NSIS (Silent install)" },
            { "scan.manual", "May require manual interaction" },
            { "scan.font_desc", "Auto-detected • {0} font(s) (.ttf/.otf)" },
            { "scan.msi_single", "Auto-detected • MSI package (Silent install)" },
            { "scan.msi_multi", "Auto-detected • {0} MSI variant(s)" },
            { "scan.auto_prefix", "Auto-detected • {0}" },
            { "scan.exe_multi", "Auto-detected • {0} variant(s)" },
            { "sysprep.desc", "Skip initial Windows setup & auto-install after reboot" },

            // SelectionForm
            { "sel.title", "Software Deployment" },
            { "sel.subtitle", "Select applications & deployment options" },
            { "sel.search_placeholder", "Search software..." },
            { "sel.btn_all", "Select all apps" },
            { "sel.tip_all", "Checks all Applications only (keeps System Options unchecked)" },
            { "sel.btn_clear", "Clear" },
            { "sel.hdr_apps", "APPLICATIONS" },
            { "sel.hdr_sys", "SYSTEM OPTIONS" },
            { "sel.empty", "No matching items found." },
            { "sel.btn_start", "Start Install" },
            { "sel.btn_sysprep", "Sysprep & Reboot" },
            { "sel.sysprep_confirm_title", "Confirm Sysprep & Reboot" },
            { "sel.sysprep_confirm_msg", "You selected 'Bypass Windows (OOBE)'. Windows will run Sysprep and restart immediately.\n\nAre you sure you want to continue?" },
            { "sel.btn_cancel", "Cancel" },
            { "sel.none_selected", "Please select at least 1 item" },
            { "sel.summary", "Selected: {0} app(s) • {1} opt(s)" },
            { "sel.btn_printer", "Printer Setup" },
            { "sel.lic_lifetime", "Lifetime" },
            { "sel.lic_days", "{0}d left" },
            { "sel.lic_today_renew", "Expires today • Renew" },
            { "sel.lic_soon_renew", "{0}d left • Renew" },
            { "sel.lic_tip_lifetime", "License: Lifetime • ID: {0}\nClick to view or update key" },
            { "sel.lic_tip_days", "Expires: {0} ({1} day(s) left) • ID: {2}\nClick to renew or update key" },

            // PrinterForm & PrinterService
            { "prt.opt_name", "Printer Setup" },
            { "res.foot_printer_wait", "Waiting for printer setup • C:\\SetupReport.txt" },
            { "prt.win_title", "USB Deployment — Printer Setup" },
            { "prt.hdr_title", "Printer Setup & Test Page" },
            { "prt.hdr_sub", "Auto-detect model, download driver & print test page" },
            { "prt.tab_usb", "USB Printer" },
            { "prt.tab_lan", "LAN Printer" },
            { "prt.lan_s1_t", "1. Connect" },
            { "prt.lan_s1_s", "LAN Network" },
            { "prt.lan_s3_t", "3. Install" },
            { "prt.lan_s3_s", "Automatic" },
            { "prt.lan_ip_lbl", "IP:" },
            { "prt.lan_ip_ph", "e.g., 192.168.1.200" },
            { "prt.lan_test_ip", "Test IP" },
            { "prt.lan_scan_btn", "Scan LAN" },
            { "prt.lan_scanning", "Searching for LAN printers..." },
            { "prt.lan_none", "No LAN Printer Found" },
            { "prt.lan_none_sub", "Click Scan LAN to find printers on the network, or enter the printer IP above." },
            { "prt.lan_offline_tag", "Unreachable" },
            { "prt.lan_offline_sub", "Cannot reach {0}. Check the IP address, network cable, or printer power." },
            { "prt.lan_nosnmp_name", "Printer at {0}" },
            { "prt.lan_nosnmp_sub", "Connected to printer, but model name could not be read. Enter the printer model below." },
            { "prt.lan_found_sub", "Found printer on network ({0}). Driver installation is needed." },
            { "prt.lan_ready_sub", "Printer '{0}' ({1}) is ready. Set default & print a test page now." },
            { "prt.lan_foot_subnet", "Subnet: {0}.0/24 • Watching: {1}" },
            { "prt.lan_step_port", "Creating network port ({0})..." },
            { "prt.lan_step_bind", "Binding printer driver ({0})..." },
            { "prt.lan_err_ip", "Invalid IP address. Enter an IPv4 or IPv6 address (e.g., 192.168.1.200)." },
            { "prt.lan_err_port", "Failed to create network port for {0}: {1}" },
            { "prt.lan_err_queue", "Installer finished, but no printer appeared for {0}. Check vendor wizard or try again." },
            { "prt.lan_item_unknown", "(Connected — unknown model)" },
            { "prt.lan_item_installed", "Installed" },
            { "prt.s1_t", "1. Connect" },
            { "prt.s1_s", "USB Cable" },
            { "prt.s2_t", "2. Check" },
            { "prt.s2_s", "Status" },
            { "prt.s3_t", "3. Install" },
            { "prt.s3_s", "Automatic" },
            { "prt.s4_t", "4. Test Print" },
            { "prt.s4_s", "Finish" },
            { "prt.rescan", "Re-scan USB" },
            { "prt.close", "Close" },
            { "prt.foot_watch", "Watching: {0}" },
            { "prt.foot_done", "Verified • Set as Windows Default Printer" },
            { "prt.foot_idle", "Waiting for USB printer device..." },
            { "prt.foot_installing", "Please keep the printer USB cable connected..." },
            { "prt.tag_none", "Not Connected" },
            { "prt.tag_unknown", "Unknown Model" },
            { "prt.tag_nodriver", "Missing Driver" },
            { "prt.tag_basic", "Basic Win Driver" },
            { "prt.tag_ready", "Driver Ready" },
            { "prt.tag_installing", "Processing..." },
            { "prt.tag_done", "Installed & Default" },
            { "prt.dev_none", "No USB Printer Detected" },
            { "prt.dev_none_sub", "Connect the printer USB cable and turn power ON, or type a model below to pre-download its driver." },
            { "prt.dev_unknown", "USB Printing Support (Generic)" },
            { "prt.dev_unknown_sub", "Windows only detected generic USB printing without an IEEE-1284 model name." },
            { "prt.dev_nodriver_sub", "Detected printer model via USB, but no matching Windows printer queue is installed yet." },
            { "prt.dev_basic_sub", "Windows uses '{0}'. Print a test page now or download full vendor drivers if needed." },
            { "prt.dev_ready_sub", "Driver '{0}' is installed on {1}. You can set default & print a test page now." },
            { "prt.dev_done_sub", "Printer '{0}' is ready on {1} and a Windows Test Page has been queued." },
            { "prt.act_wait_title", "Search & download driver" },
            { "prt.act_wait_desc", "Connect printer to auto-detect, or enter model below." },
            { "prt.act_ready_title", "Pre-installed Windows Driver Found" },
            { "prt.act_ready_desc", "Print a test page now, or search for full vendor drivers." },
            { "prt.act_manual_title", "Search & download driver" },
            { "prt.act_manual_desc", "Model unreadable — enter the printer name from its label." },
            { "prt.act_dl_title", "Search & download driver" },
            { "prt.act_dl_desc", "Click Search to download; setup runs automatically once complete." },
            { "prt.act_watch_title", "Waiting for download in browser..." },
            { "prt.act_watch_desc", "Download the driver in your browser, or browse a local installer file." },
            { "prt.act_inst_title", "Automating driver install & verification..." },
            { "prt.act_done_title", "Setup Complete & Test Page Sent!" },
            { "prt.act_done_desc", "'{0}' is set as default and a Windows Test Page was sent. Verify the printed page before handover." },
            { "prt.act_err_title", "Printer setup incomplete" },
            { "prt.model_lbl", "Printer model" },
            { "prt.model_lbl_warn", "Printer model (from device label)" },
            { "prt.model_ph", "e.g., Canon LBP 2900, HP LaserJet 1020..." },
            { "prt.model_hint_auto", "" },
            { "prt.model_hint_manual", "" },
            { "prt.model_hint_idle", "" },
            { "prt.btn_search", "Find & Download" },
            { "prt.btn_reopen_web", "Reopen Browser" },
            { "prt.btn_pick_file", "Choose file..." },
            { "prt.ms_alt_prefix", "Vendor site blocked? " },
            { "prt.ms_alt_link", "Download from Microsoft Catalog" },
            { "prt.ms_watch_tip", "Pick the latest 'Drivers (Printers)' + 'Windows 10 and later' entry and click Download. Setup runs automatically." },
            { "prt.btn_test_now", "Set Default & Test" },
            { "prt.btn_search_other", "Search Driver" },
            { "prt.btn_print_again", "Print Another Test Page" },
            { "prt.btn_cancel_watch", "Stop Watching" },
            { "prt.select_device", "USB Device:" },
            { "prt.err_no_internet", "No Internet connection to open driver search. You can still select an existing local file." },
            { "prt.err_no_extract_tool", "Cannot auto-extract {0}. Please install WinRAR or extract manually and pick the .exe/.inf file." },
            { "prt.err_no_setup_or_inf", "No installer (.exe/.msi) or driver (.inf) files were found in the package." },
            { "prt.err_install_code", "Installer exited with error code {0}." },
            { "prt.err_inf_failed", "Failed to install (.inf) printer drivers automatically." },
            { "prt.err_no_queue", "Setup finished, but Windows hasn't detected a USB printer. Check cable/power and click Re-scan." },
            { "prt.err_print_cmd", "Failed to set default printer or print test page (ExitCode={0})." },
            { "prt.step_wait_file", "Detected new file: {0} (waiting for download to finish)..." },
            { "prt.step_extracting", "Extracting driver archive: {0}..." },
            { "prt.step_running_exe", "Running installer: {0} (follow on-screen prompts if shown)..." },
            { "prt.step_running_inf", "Automatically installing (.inf) printer drivers..." },
            { "prt.step_wait_usb", "Checking printer connection on USB port..." },
            { "prt.step_printing", "Setting '{0}' as default & printing test page..." },
            { "prt.file_filter", "Driver Packages (*.cab;*.exe;*.msi;*.zip;*.rar;*.7z;*.inf)|*.cab;*.exe;*.msi;*.zip;*.rar;*.7z;*.inf" },

            // ProgressForm (Sysprep + Stage 1)
            { "prg.close", "Close" },
            { "prg.sys_title", "Configuring automated Windows setup..." },
            { "prg.sys_sub", "The system will restart automatically once preparation finishes." },
            { "prg.sys_step_init", "Verifying installer files on USB drive..." },
            { "prg.sys_foot", "Please do not unplug the USB drive..." },
            { "prg.sys_ok_title", "Setup complete! Restarting..." },
            { "prg.sys_ok_step", "Keep the USB connected for automatic installation after reboot." },
            { "prg.sys_ok_foot", "Restarting Windows..." },
            { "prg.sys_err_title", "Windows setup configuration failed" },
            { "prg.sys_err_step", "Automated setup was aborted safely." },
            { "prg.sys_err_foot", "Please check the source files on your USB drive." },

            { "prg.s1_title", "Copying installation files..." },
            { "prg.s1_sub", "Please keep the USB drive connected until copying completes." },
            { "prg.s1_step_init", "Preparing to copy files to C:\\SetupTemp..." },
            { "prg.s1_foot_init", "Processing..." },
            { "prg.s1_ok_title", "Copy complete! Safe to unplug USB" },
            { "prg.s1_ok_sub", "You can unplug this USB drive now for another PC. Installation continues locally." },
            { "prg.s1_ok_step", "Status: Ready — Safe to Unplug USB Drive" },
            { "prg.s1_countdown", "Auto-closing in {0}s (or when USB is unplugged)" },
            { "prg.s1_err_title", "File copy failed" },
            { "prg.s1_err_step", "Please check the USB connection and available disk space." },
            { "prg.s1_err_foot", "Unable to continue deployment." },

            // DeployResultForm (Stage 2)
            { "res.title_run", "Installing software..." },
            { "res.sub_run", "Please do not turn off your computer during installation" },
            { "res.col_item", "Item" },
            { "res.col_status", "Status" },
            { "res.col_detail", "Details" },
            { "res.foot_init", "Initializing..." },
            { "res.foot_proc", "Processing {0} item(s)..." },
            { "res.title_ok", "Installation Complete" },
            { "res.sub_ok", "Installed: {0} • Existing: {1} • 0 errors" },
            { "res.btn_close_now", "Close Now" },
            { "res.foot_autoclose", "Auto-closing in {0}s • Report saved to C:\\SetupReport.txt" },
            { "res.title_warn", "Finished (with issues)" },
            { "res.sub_warn", "{0} item(s) had errors. Temporary installers at C:\\SetupTemp were kept for retry." },
            { "res.foot_warn", "{0} OK • {1} failed" },
            { "res.btn_retry", "Retry Failed" },
            { "res.btn_opendir", "Installer Folder" },
            { "res.btn_open_report", "View Report" },
            { "res.btn_close", "Close" },
            { "res.confirm_clean_title", "Clean Up Temporary Files" },
            { "res.confirm_clean_msg", "{0} item(s) did not complete.\nClean up temporary setup files in C:\\SetupTemp before closing?" },
            { "res.log_start", "Starting installation from {0}" },
            { "res.log_noconfig", "Unable to read SetupConfig.json." },
            { "res.log_manual", "  -> Manual installer: {0}" },
            { "res.log_retry", "User requested retry for {0} failed item(s)..." },

            // Status labels
            { "st.pending", "Pending" },
            { "st.installing", "Installing..." },
            { "st.success", "Success" },
            { "st.skipped", "Skipped" },
            { "st.failed", "Failed" },
            { "st.error", "Error" },

            // FontInstaller
            { "fnt.no_dir", "Fonts folder not found" },
            { "fnt.no_files", "No valid font files found" },
            { "fnt.progress", "Installing {0} / {1} fonts..." },
            { "fnt.fail", "Installed {0}, existed {1}, failed {2} font(s)" },
            { "fnt.existed", "All {0} font(s) already installed" },
            { "fnt.ok", "Installed {0} new font(s) ({1} existed)" },

            // AppInstaller
            { "inst.log_proc", "Processing: {0}..." },
            { "inst.running", "Running..." },
            { "inst.skipped", "Already installed (Skipped)" },
            { "inst.no_exe", "Installer file not found" },
            { "inst.fail_code", "Installation failed (Exit code {0})" },
            { "inst.not_found_after", "Application not found after install" },
            { "inst.postcopy_fail", "Failed to copy license file (rarreg.key)" },
            { "inst.ok", "Installed successfully" },
            { "inst.chr_no_exe", "Chrome installer not found" },
            { "inst.chr_net_log", "Checking Internet connection (up to 30s)..." },
            { "inst.chr_net_ui", "Checking Internet connection..." },
            { "inst.chr_no_net", "No Internet connection (timed out after 30s)" },
            { "inst.chr_dl_1", "Downloading & installing Chrome..." },
            { "inst.chr_dl_2", "Retrying download (attempt 2)..." },
            { "inst.chr_retry_log", "Chrome install incomplete, retrying..." },
            { "inst.chr_fail_code", "Chrome install failed (Exit code {0})" },
            { "inst.chr_not_found", "Chrome not found after installation" },
            { "inst.uni_no_exe", "UniKeyNT.exe not found" },
            { "inst.uni_copy_fail", "Failed to copy UniKey to {0}" },
            { "inst.uni_ok", "Created Desktop shortcut & startup entry" },
            { "inst.uni_lnk_fail", "Failed to create UniKey Desktop shortcut" },
            { "inst.twk_ok", "Disabled AC Sleep & enabled This PC icon" },
            { "inst.twk_fail", "Failed to apply all system settings" },
            { "inst.twk_loc_ok", "Set UTC+7 timezone & dd/MM/yyyy format" },
            { "inst.twk_loc_fail", "Failed to set UTC+7 timezone (ExitCode={0})" },
            { "inst.twk_wu_paused", "Paused Windows Update for 35 days" },
            { "inst.twk_wu_enabled", "Enabled automatic Windows Update" },
            { "inst.twk_wu_fail", "Failed to configure Windows Update: {0}" },
            { "inst.twk_sc_ok", "Created {0} Desktop shortcut(s) ({1})" },
            { "inst.twk_sc_none", "Chrome/Office/Foxit not found for shortcuts" },
            { "inst.twk_def_ok", "Imported default associations (DISM): {0}" },
            { "inst.twk_def_none", "Chrome or Foxit not installed for default apps" },
            { "inst.twk_def_fail", "Failed to import default apps (ExitCode={0})" },
            { "inst.oem_ing", "Removing pre-installed Office..." },
            { "inst.oem_left", "Remaining Office files: {0}" },
            { "inst.oem_ok", "Pre-installed Office removed cleanly" },
            { "inst.off_no_exe", "Office setup.exe not found" },
            { "inst.off_log", "Installing Office 2016 Pro (no timeout)..." },
            { "inst.off_ui", "Installing Office 2016 (may take several minutes)..." },
            { "inst.off_fail_code", "Office install failed (Exit code {0})" },
            { "inst.off_no_word", "Word not found after installation" },
            { "inst.off_ok", "Office 2016 installed successfully" },
            { "inst.msi_no_exe", "MSI package not found" },
            { "inst.msi_ok", "MSI package installed successfully" },
            { "inst.msi_fail_code", "MSI install failed (Exit code {0})" },
            { "inst.exception", "Exception: {0}" },

            // Report
            { "rpt.title", "DEPLOYMENT SUMMARY REPORT - {0}" },
            { "rpt.manual", "          -> Manual installer: {0}" },
            { "rpt.summary", "Summary: {0} succeeded | {1} skipped | {2} failed | {3} errors" },
            { "rpt.log", "Detailed log: {0}" }
        };
    }
}
