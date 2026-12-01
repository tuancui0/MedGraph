/**
 * A fictional world for trying MedGraph. None of it is real and none of it is medical.
 * Every name starts with [DEMO] so that it cannot be mistaken for study material.
 */
const d = (name) => `[DEMO] ${name}`;

const lesson = (type, name, summary, role, parts, tip) => ({
  type, name: d(name), aliases: [`Demo ${name}`], summary: `Bài hư cấu: ${summary}`,
  objectives: [`Kể lại được vai trò của ${name.toLowerCase()} trong câu chuyện`, 'Thử đánh dấu, ghi chú và hoàn thành bài'],
  theory: [
    'Đây là nội dung hư cấu để thử phần mềm. Không có điều nào dưới đây là thật.',
    { h: 'Vai trò' }, role,
    { h: 'Thành phần' }, parts,
    { h: 'Mẹo thử phần mềm' }, tip,
  ],
});

export const reference = { type: 'Other', title: '[DEMO] Nguồn giả — không phải tài liệu thật', publisher: 'Dữ liệu demo MedGraph' };
export const NOTE = 'Dữ liệu demo hư cấu, không phải kiến thức y khoa.';

export const lessons = {
  library: lesson('Concept', 'Thư viện Mây', 'một thư viện trôi trên mây.', 'Thư viện Mây lưu giữ những cuốn sách chỉ đọc được khi trời quang. Mọi khu khác trong thư viện đều thuộc về nó.', ['Sảnh đón gió', 'Mười hai kệ lơ lửng', 'Một cầu thang bằng sương'], 'Bôi chọn một câu trong bài rồi chọn màu để đánh dấu.'),
  shelf: lesson('Other', 'Kệ Gió', 'chiếc kệ tự xoay theo hướng gió.', 'Kệ Gió sắp sách theo hướng gió trong ngày.', ['Ba tầng gỗ nhẹ', 'Một chong chóng đồng'], 'Bấm nút Bookmark rồi tải lại trang để xem dấu còn đó.'),
  lantern: lesson('Other', 'Đèn Lồng Đọc', 'chiếc đèn sáng hơn khi người đọc chăm chú.', 'Đèn Lồng Đọc điều chỉnh ánh sáng cho cả phòng đọc.', ['Khung tre', 'Giấy dó màu hổ phách'], 'Viết một ghi chú riêng ở khung bên phải.'),
  catalog: lesson('Procedure', 'Quy trình mượn sách mây', 'cách mượn một cuốn sách không có thật.', 'Người mượn gọi tên sách ba lần rồi chờ đám mây hạ xuống.', ['Gọi tên sách', 'Chờ đám mây', 'Ký vào sổ gió', 'Trả sách trước khi trời mưa'], 'Bấm Mark as completed rồi mở trang Progress.'),
  keeper: lesson('Concept', 'Người Giữ Mây', 'nhân vật trông coi thư viện.', 'Người Giữ Mây quyết định kệ nào được mở trong ngày.', ['Chiếc áo màu trời', 'Chùm chìa khóa bằng pha lê'], 'Mở nút Open in graph để xem các mối liên hệ.'),
  garden: lesson('Concept', 'Khu vườn Sao', 'khu vườn trồng những cây phát sáng.', 'Khu vườn Sao cung cấp ánh sáng đêm cho cả thị trấn tưởng tượng.', ['Luống cây sao', 'Giếng ánh trăng', 'Lối đi lát đá phát quang'], 'Trong đồ thị, nháy đúp một nút để mở rộng.'),
  seed: lesson('Other', 'Hạt Giống Sáng', 'hạt giống nảy mầm khi nghe nhạc.', 'Hạt Giống Sáng là khởi đầu của mọi cây trong vườn.', ['Vỏ bạc', 'Lõi phát sáng'], 'Thử lọc đồ thị theo loại khái niệm.'),
  well: lesson('Other', 'Giếng Ánh Trăng', 'cái giếng chứa ánh trăng thay cho nước.', 'Giếng Ánh Trăng tưới cây vào những đêm không mây.', ['Thành giếng đá trắng', 'Gàu bằng lá bạc'], 'Thử xem đồ thị ở chế độ danh sách.'),
  watering: lesson('Procedure', 'Quy trình tưới ánh trăng', 'cách tưới cây bằng ánh trăng.', 'Người làm vườn múc ánh trăng và rưới theo vòng tròn.', ['Đợi trăng lên', 'Múc một gàu', 'Rưới quanh gốc', 'Hát một câu ngắn'], 'Làm quiz về khu vườn sau khi đọc.'),
  moth: lesson('Concept', 'Bướm Đêm Thủ Thư', 'loài bướm mang tin giữa vườn và thư viện.', 'Bướm Đêm Thủ Thư nối khu vườn với Thư viện Mây.', ['Đôi cánh in chữ', 'Chiếc râu phát tín hiệu'], 'Tìm đường đi giữa hai nút trong đồ thị.'),
  workshop: lesson('Concept', 'Xưởng Đồng Hồ Ngược', 'xưởng làm những chiếc đồng hồ chạy lùi.', 'Xưởng Đồng Hồ Ngược giữ nhịp thời gian cho thị trấn.', ['Bàn thợ dài', 'Tủ bánh răng', 'Quả lắc lớn'], 'Dùng ô tìm kiếm trên thanh trên cùng.'),
  gear: lesson('Other', 'Bánh Răng Lặng', 'bánh răng quay mà không phát tiếng.', 'Bánh Răng Lặng truyền chuyển động trong mọi chiếc đồng hồ ngược.', ['Mười bảy răng', 'Trục ngọc lục bảo'], 'Thu hẹp cửa sổ để thử giao diện điện thoại.'),
  pendulum: lesson('Other', 'Quả Lắc Mơ', 'quả lắc đung đưa theo giấc mơ.', 'Quả Lắc Mơ điều chỉnh tốc độ của đồng hồ.', ['Thân đồng', 'Đĩa khắc hình trăng'], 'Mở trang Dashboard để xem bài đọc gần đây.'),
  repair: lesson('Procedure', 'Quy trình lên dây ngược', 'cách lên dây một chiếc đồng hồ chạy lùi.', 'Thợ xoay chìa ngược chiều kim cho đến khi nghe tiếng chuông.', ['Mở nắp', 'Tra chìa', 'Xoay bảy vòng', 'Đóng nắp'], 'Đánh dấu bài này để ôn lại sau.'),
  bell: lesson('Concept', 'Chuông Báo Hôm Qua', 'chiếc chuông reo vào ngày hôm trước.', 'Chuông Báo Hôm Qua nhắc người dân những việc đã quên.', ['Vỏ đồng thau', 'Búa gõ nhỏ'], 'Xem phần Related knowledge ở cuối bài.'),
};

const area = (name, description, curriculum) => ({ specialty: { name: d(name), description: `${description} Dữ liệu giả.` }, curriculum });

export const areas = [
  area('Thị trấn — Thư viện', 'Khu thư viện hư cấu.', { [d('Đọc sách trên mây')]: { [d('Làm quen thư viện')]: {
    [d('Không gian thư viện')]: ['library', 'shelf', 'lantern'], [d('Mượn và trông coi')]: ['catalog', 'keeper'] } } }),
  area('Thị trấn — Khu vườn', 'Khu vườn hư cấu.', { [d('Trồng cây phát sáng')]: { [d('Khu vườn ban đêm')]: {
    [d('Cây và giếng')]: ['garden', 'seed', 'well'], [d('Chăm sóc vườn')]: ['watering', 'moth'] } } }),
  area('Thị trấn — Xưởng đồng hồ', 'Xưởng thủ công hư cấu.', { [d('Đồng hồ chạy ngược')]: { [d('Trong xưởng')]: {
    [d('Linh kiện')]: ['workshop', 'gear', 'pendulum'], [d('Vận hành')]: ['repair', 'bell'] } } }),
];

/** [source, relation type, target, reference key, certainty] */
export const relations = [
  ['shelf', 'PART_OF', 'library'], ['lantern', 'PART_OF', 'library'], ['catalog', 'ASSOCIATED_WITH', 'library'],
  ['keeper', 'REGULATES', 'shelf'], ['keeper', 'ASSOCIATED_WITH', 'catalog', undefined, 'ContextDependent'],
  ['seed', 'PART_OF', 'garden'], ['well', 'PART_OF', 'garden'], ['watering', 'ASSOCIATED_WITH', 'well'],
  ['watering', 'REGULATES', 'seed', undefined, 'ContextDependent'], ['moth', 'ASSOCIATED_WITH', 'garden'],
  ['moth', 'ASSOCIATED_WITH', 'library', undefined, 'Uncertain'], ['lantern', 'CAUSES', 'moth', undefined, 'Uncertain'],
  ['gear', 'PART_OF', 'workshop'], ['pendulum', 'PART_OF', 'workshop'], ['pendulum', 'REGULATES', 'gear'],
  ['repair', 'ASSOCIATED_WITH', 'gear'], ['repair', 'CAUSES', 'bell', undefined, 'ContextDependent'],
  ['bell', 'ASSOCIATED_WITH', 'pendulum'], ['bell', 'ASSOCIATED_WITH', 'keeper', undefined, 'Uncertain'],
];

const option = (text, isCorrect = false) => ({ text, isCorrect });
const pair = (text, matchText) => ({ text, matchText, isCorrect: true });
const q = (type, lesson, prompt, explanation, options) => ({ type, lesson, prompt: `[DEMO] ${prompt}`, explanation, options });

export const quizzes = [
  { title: d('Quiz Thư viện Mây'), topic: d('Không gian thư viện'), questions: [
    q('SingleChoice', 'library', 'Thư viện trong câu chuyện trôi ở đâu?', 'Thư viện Mây trôi trên mây.', [option('Trên mây', true), option('Dưới biển'), option('Trong hang')]),
    q('MultipleChoice', 'library', 'Chọn những thành phần của Thư viện Mây.', 'Sảnh đón gió và kệ lơ lửng được nêu trong bài.', [option('Sảnh đón gió', true), option('Kệ lơ lửng', true), option('Quả lắc lớn'), option('Giếng đá trắng')]),
    q('TrueFalse', 'shelf', 'Kệ Gió sắp sách theo hướng gió.', 'Bài Kệ Gió nói như vậy.', [option('Đúng', true), option('Sai')]),
  ] },
  { title: d('Quiz Khu vườn Sao'), topic: d('Cây và giếng'), questions: [
    q('SingleChoice', 'well', 'Giếng Ánh Trăng chứa gì?', 'Giếng chứa ánh trăng thay cho nước.', [option('Ánh trăng', true), option('Nước mưa'), option('Cát')]),
    q('FillBlank', 'seed', 'Hạt Giống Sáng nảy mầm khi nghe ___.', 'Hạt nảy mầm khi nghe nhạc.', [option('nhạc', true), option('âm nhạc', true)]),
    q('Matching', 'garden', 'Ghép mỗi thứ với mô tả.', 'Theo các bài trong khu vườn.', [pair('Hạt Giống Sáng', 'Vỏ bạc'), pair('Giếng Ánh Trăng', 'Gàu lá bạc'), pair('Bướm Đêm', 'Cánh in chữ')]),
  ] },
  { title: d('Quiz Xưởng đồng hồ'), topic: d('Linh kiện'), questions: [
    q('SingleChoice', 'gear', 'Bánh Răng Lặng có bao nhiêu răng?', 'Bài nêu mười bảy răng.', [option('17', true), option('7'), option('70')]),
    q('TrueFalse', 'workshop', 'Đồng hồ trong xưởng chạy lùi.', 'Xưởng làm đồng hồ chạy lùi.', [option('Đúng', true), option('Sai')]),
    q('FillBlank', 'repair', 'Khi lên dây, thợ xoay chìa ___ vòng. (viết bằng số)', 'Bài nêu bảy vòng.', [option('7', true)]),
  ] },
  { title: d('Quiz tổng hợp thị trấn'), topic: d('Chăm sóc vườn'), questions: [
    q('SingleChoice', 'moth', 'Ai mang tin giữa vườn và thư viện?', 'Bướm Đêm Thủ Thư nối hai nơi.', [option('Bướm Đêm Thủ Thư', true), option('Người Giữ Mây'), option('Quả Lắc Mơ')]),
    q('SingleChoice', 'bell', 'Chuông Báo Hôm Qua reo khi nào?', 'Chuông reo vào ngày hôm trước.', [option('Ngày hôm trước', true), option('Giữa trưa mai'), option('Không bao giờ')]),
    q('MultipleChoice', 'catalog', 'Những bước nào có trong quy trình mượn sách mây?', 'Gọi tên sách và ký sổ gió là hai bước trong bài.', [option('Gọi tên sách', true), option('Ký vào sổ gió', true), option('Xoay bảy vòng')]),
  ] },
];
