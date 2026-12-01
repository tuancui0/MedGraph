/**
 * Starter content for nursing and medical students, in Vietnamese.
 *
 * DRAFT, AI-WRITTEN, NOT MEDICALLY REVIEWED. Each lesson summarises only the cited page, as read on ACCESSED.
 * import.mjs submits it for review; a qualified person must check it against the source before publishing.
 * Vietnamese Ministry of Health rules and local protocols were not consulted.
 */
export const ACCESSED = '2026-12-01';
export const CHANGE_NOTE = `Bản nháp do AI soạn từ nguồn trích dẫn (truy cập ${ACCESSED}). Cần người có chuyên môn đối chiếu nguồn và quy định hiện hành của Bộ Y tế trước khi xuất bản.`;

const cdc = (title, url, year) => ({ type: 'Website', title, publisher: 'Centers for Disease Control and Prevention (CDC)', url, publicationYear: year });
const guideline = (title, url) => ({ type: 'Guideline', title, publisher: 'Centers for Disease Control and Prevention (CDC)', url, publicationYear: 2008 });
const who = (title, url, year) => ({ type: 'Website', title, publisher: 'World Health Organization', url, publicationYear: year });
const CDC = 'https://www.cdc.gov/';
const WHO = 'https://www.who.int/news-room/fact-sheets/detail/';

export const references = {
  hands: cdc('Clinical Safety: Hand Hygiene for Healthcare Workers', `${CDC}clean-hands/hcp/clinical-safety/index.html`, 2024),
  standard: cdc('Standard Precautions for All Patient Care', `${CDC}infection-control/hcp/basics/standard-precautions.html`, 2024),
  transmission: cdc('Transmission-Based Precautions', `${CDC}infection-control/hcp/basics/transmission-based-precautions.html`, 2024),
  injection: cdc('Safe Injection Practices to Prevent Transmission of Infections to Patients', `${CDC}injection-safety/hcp/clinical-guidance/index.html`, 2024),
  intro: guideline('Guideline for Disinfection and Sterilization in Healthcare Facilities (2008): Introduction, Methods, Definition of Terms', `${CDC}infection-control/hcp/disinfection-sterilization/introduction-methods-definition-of-terms.html`),
  spaulding: guideline('Guideline for Disinfection and Sterilization in Healthcare Facilities (2008): A Rational Approach to Disinfection and Sterilization', `${CDC}infection-control/hcp/disinfection-sterilization/rational-approach.html`),
  cleaning: guideline('Guideline for Disinfection and Sterilization in Healthcare Facilities (2008): Cleaning', `${CDC}infection-control/hcp/disinfection-sterilization/cleaning.html`),
  pressure: cdc('Measuring Your Blood Pressure', `${CDC}high-blood-pressure/measure/index.html`, 2024),
  hypertension: who('Hypertension (fact sheet)', `${WHO}hypertension`, 2025),
  safety: who('Patient safety (fact sheet)', `${WHO}patient-safety`, 2023),
  falls: who('Falls (fact sheet)', `${WHO}falls`, 2026),
  waste: who('Health-care waste (fact sheet)', `${WHO}health-care-waste`, 2024),
  sepsis: who('Sepsis (fact sheet)', `${WHO}sepsis`, 2024),
  amr: who('Antimicrobial resistance (fact sheet)', `${WHO}antimicrobial-resistance`, 2026),
};

export const specialty = {
  name: 'Điều dưỡng cơ bản',
  description: 'Kiến thức nền cho sinh viên điều dưỡng và y: kiểm soát nhiễm khuẩn, an toàn người bệnh, huyết áp.',
};

/** subject → chapter → topic → lesson keys */
export const curriculum = {
  'Kiểm soát nhiễm khuẩn': {
    'Phòng ngừa lây nhiễm': {
      'Vệ sinh tay và găng tay': ['handTiming', 'handTechnique', 'gloves'],
      'Phòng ngừa chuẩn và theo đường lây': ['standard', 'transmission', 'contact', 'droplet', 'airborne'],
      'Tiêm an toàn và chất thải y tế': ['injection', 'waste'],
    },
    'Xử lý dụng cụ và kháng thuốc': {
      'Làm sạch, khử khuẩn, tiệt khuẩn': ['cleaning', 'disinfection', 'spaulding'],
      'Kháng thuốc và nhiễm khuẩn huyết': ['amr', 'sepsis'],
    },
  },
  'An toàn người bệnh và theo dõi': {
    'An toàn người bệnh': { 'Nguy cơ thường gặp': ['safety', 'harm', 'falls'] },
    'Huyết áp': { 'Đo và nhận biết bất thường': ['hypertension', 'measure', 'crisis'] },
  },
};

// Lesson building blocks: a string is a paragraph, a list is a bullet list, { h } is a heading.
const lesson = (type, name, alias, source, locator, summary, objectives, theory) =>
  ({ type, name, aliases: [alias], source, locator, summary, objectives, theory });

export const lessons = {
  handTiming: lesson('Procedure', 'Thời điểm vệ sinh tay', 'Hand hygiene moments', 'hands', 'Know when to clean your hands',
    'Những thời điểm nhân viên y tế cần vệ sinh tay và khi nào bắt buộc rửa bằng xà phòng và nước.',
    ['Kể được các thời điểm cần vệ sinh tay khi chăm sóc người bệnh', 'Chọn đúng dung dịch chứa cồn hay xà phòng và nước'],
    ['Vệ sinh tay bảo vệ cả người bệnh và nhân viên y tế. Theo CDC, vệ sinh tay gồm rửa tay với xà phòng và nước, chà tay bằng dung dịch chứa cồn, và vệ sinh tay ngoại khoa.',
      { h: 'Khi nào cần vệ sinh tay' },
      ['Ngay trước khi chạm vào người bệnh', 'Trước khi làm thủ thuật vô khuẩn hoặc thao tác dụng cụ xâm lấn', 'Khi chuyển từ vùng bẩn sang vùng sạch trên cùng một người bệnh', 'Sau khi chạm vào người bệnh hoặc môi trường quanh người bệnh', 'Sau khi tiếp xúc với máu, dịch cơ thể hoặc bề mặt nhiễm bẩn', 'Ngay sau khi tháo găng'],
      { h: 'Chọn phương pháp' },
      'Khi tay không bẩn nhìn thấy được, dung dịch chứa cồn được ưu tiên trong phần lớn tình huống lâm sàng.',
      'Rửa tay bằng xà phòng và nước trong các trường hợp:',
      ['Tay bẩn nhìn thấy được', 'Trước khi ăn', 'Sau khi đi vệ sinh', 'Khi chăm sóc người bệnh nghi ngờ hoặc xác định nhiễm trong đợt bùng phát C. difficile hoặc norovirus']]),
  handTechnique: lesson('Procedure', 'Kỹ thuật chà tay và rửa tay', 'Handrub and handwashing technique', 'hands', 'How to use ABHS; how to wash hands',
    'Các bước chà tay bằng dung dịch chứa cồn và rửa tay bằng xà phòng, cùng những vị trí hay bị bỏ sót.',
    ['Thực hiện đúng trình tự chà tay và rửa tay', 'Nhận biết các vị trí dễ bỏ sót'],
    [{ h: 'Chà tay bằng dung dịch chứa cồn' },
      ['Lấy đủ lượng dung dịch vào tay; hiệu quả phụ thuộc vào thể tích sử dụng', 'Chà khắp mọi bề mặt bàn tay cho đến khi khô, khoảng 20 giây', 'Chú ý ngón cái, đầu ngón tay và kẽ ngón'],
      { h: 'Rửa tay bằng xà phòng và nước' },
      ['Làm ướt tay', 'Lấy lượng xà phòng theo khuyến cáo của nhà sản xuất', 'Chà mạnh ít nhất 15 giây, phủ khắp bàn tay và ngón tay (một số tổ chức khuyến cáo ít nhất 20 giây)', 'Rửa sạch, lau bằng khăn dùng một lần và dùng khăn để khóa vòi', 'Tránh dùng nước nóng để không làm khô da']]),
  gloves: lesson('Procedure', 'Sử dụng găng tay đúng cách', 'Glove use', 'hands', 'Know when to wear (and change) gloves',
    'Găng tay không thay thế vệ sinh tay. Bài nêu khi nào mang, khi nào thay găng.',
    ['Nêu được chỉ định mang găng', 'Nêu được thời điểm phải thay găng'],
    ['Găng tay không thay thế cho vệ sinh tay. Nếu thao tác cần găng, hãy vệ sinh tay trước khi mang găng và luôn vệ sinh tay sau khi tháo găng. Tháo găng cẩn thận để tránh nhiễm bẩn bàn tay.',
      { h: 'Khi nào mang găng' },
      ['Theo Phòng ngừa chuẩn: khi dự kiến tiếp xúc với máu hoặc chất có khả năng lây nhiễm, niêm mạc, da không nguyên vẹn, da hoặc dụng cụ có thể bị nhiễm bẩn', 'Khi người bệnh đang áp dụng phòng ngừa theo đường lây có yêu cầu mang găng'],
      { h: 'Khi nào thay găng và vệ sinh tay' },
      ['Găng bị rách, hỏng', 'Găng dính máu hoặc dịch cơ thể sau một thao tác', 'Chuyển từ vùng bẩn sang vùng sạch trên cùng người bệnh', 'Chuyển sang chăm sóc người bệnh khác', 'Trước khi rời buồng bệnh']]),
  standard: lesson('Concept', 'Phòng ngừa chuẩn', 'Standard Precautions', 'standard', 'Recommendation details',
    'Phòng ngừa chuẩn áp dụng cho mọi người bệnh, dựa trên đánh giá nguy cơ.',
    ['Giải thích phạm vi áp dụng của Phòng ngừa chuẩn', 'Kể được các thành phần chính'],
    ['Phòng ngừa chuẩn được áp dụng cho mọi người bệnh trong mọi hoạt động chăm sóc. Biện pháp dựa trên đánh giá nguy cơ, thực hành hợp lý và sử dụng phương tiện phòng hộ cá nhân để bảo vệ nhân viên y tế và ngăn lây nhiễm giữa người bệnh.',
      { h: 'Các thành phần' },
      ['Vệ sinh tay', 'Dùng phương tiện phòng hộ cá nhân khi dự kiến phơi nhiễm với chất lây nhiễm', 'Vệ sinh hô hấp và quy tắc khi ho', 'Sắp xếp người bệnh phù hợp', 'Xử lý, làm sạch và khử khuẩn thiết bị, dụng cụ và môi trường', 'Xử lý đồ vải cẩn thận', 'Thực hành tiêm an toàn và xử lý kim đúng cách', 'Mang khẩu trang phẫu thuật khi chọc dò tủy sống']]),
  transmission: lesson('Concept', 'Phòng ngừa theo đường lây truyền', 'Transmission-Based Precautions', 'transmission', 'At a glance',
    'Tầng phòng ngừa thứ hai, bổ sung cho Phòng ngừa chuẩn, gồm tiếp xúc, giọt bắn và không khí.',
    ['Phân biệt với Phòng ngừa chuẩn', 'Kể được ba nhóm phòng ngừa'],
    ['Phòng ngừa theo đường lây truyền là tầng thứ hai của kiểm soát nhiễm khuẩn cơ bản. Biện pháp này được áp dụng thêm, cùng với Phòng ngừa chuẩn, cho người bệnh có thể đang nhiễm hoặc mang tác nhân cần biện pháp bổ sung.',
      ['Phòng ngừa lây qua tiếp xúc', 'Phòng ngừa lây qua giọt bắn', 'Phòng ngừa lây qua không khí']]),
  contact: lesson('Procedure', 'Phòng ngừa lây qua tiếp xúc', 'Contact Precautions', 'transmission', 'Contact Precautions',
    'Biện pháp cho người bệnh có nguy cơ lây qua tiếp xúc trực tiếp hoặc qua môi trường.',
    ['Chọn đúng phương tiện phòng hộ', 'Quản lý dụng cụ, vận chuyển và vệ sinh buồng bệnh'],
    ['Áp dụng cho người bệnh đã biết hoặc nghi ngờ nhiễm tác nhân có nguy cơ lây qua tiếp xúc.',
      ['Xếp buồng riêng nếu có tại bệnh viện cấp tính', 'Mang áo choàng và găng cho mọi tương tác có thể chạm vào người bệnh hoặc môi trường quanh người bệnh; mang khi vào buồng và bỏ trước khi ra', 'Hạn chế vận chuyển ra ngoài buồng; khi cần, che phủ vùng nhiễm, bỏ phương tiện phòng hộ bẩn, vệ sinh tay và mang bộ sạch', 'Ưu tiên dụng cụ dùng một lần hoặc dùng riêng; nếu dùng chung phải làm sạch và khử khuẩn trước khi dùng cho người khác', 'Làm sạch, khử khuẩn buồng thường xuyên, ví dụ ít nhất mỗi ngày, chú ý bề mặt hay chạm']]),
  droplet: lesson('Procedure', 'Phòng ngừa lây qua giọt bắn', 'Droplet Precautions', 'transmission', 'Droplet Precautions',
    'Biện pháp cho tác nhân lây qua giọt hô hấp sinh ra khi ho, hắt hơi hoặc nói.',
    ['Nêu được biện pháp kiểm soát nguồn', 'Nêu được yêu cầu phòng hộ và vận chuyển'],
    ['Áp dụng cho người bệnh đã biết hoặc nghi ngờ nhiễm tác nhân lây qua giọt hô hấp do ho, hắt hơi hoặc nói.',
      ['Kiểm soát nguồn: cho người bệnh đeo khẩu trang', 'Xếp buồng riêng nếu có thể', 'Mang khẩu trang khi vào buồng hoặc khu vực người bệnh', 'Hạn chế vận chuyển; khi cần, người bệnh đeo khẩu trang và tuân thủ vệ sinh hô hấp']]),
  airborne: lesson('Procedure', 'Phòng ngừa lây qua không khí', 'Airborne Precautions', 'transmission', 'Airborne Precautions',
    'Biện pháp cho tác nhân lây qua không khí như lao, sởi, thủy đậu.',
    ['Kể ví dụ bệnh lây qua không khí', 'Nêu yêu cầu về buồng cách ly và khẩu trang hô hấp'],
    ['Áp dụng cho người bệnh đã biết hoặc nghi ngờ nhiễm tác nhân lây qua không khí, ví dụ lao, sởi, thủy đậu, herpes zoster lan tỏa.',
      ['Cho người bệnh đeo khẩu trang', 'Xếp vào buồng cách ly lây truyền qua không khí (AIIR); nếu chưa có, đeo khẩu trang cho người bệnh và để trong buồng riêng đóng kín cửa cho đến khi chuyển đi hoặc về nhà', 'Nhân viên y tế dùng khẩu trang hô hấp N95 trở lên đã được thử độ khít', 'Khi có người đã miễn dịch, hạn chế nhân viên chưa miễn dịch vào buồng người bệnh sởi, thủy đậu, zoster lan tỏa hoặc đậu mùa', 'Hạn chế vận chuyển; người bệnh đeo khẩu trang phẫu thuật khi ra ngoài', 'Tiêm phòng sớm cho người chưa miễn dịch sau phơi nhiễm không được bảo vệ với bệnh phòng được bằng vắc xin']]),
  injection: lesson('Procedure', 'Thực hành tiêm an toàn', 'Safe injection practices', 'injection', 'Recommendations IV.H',
    'Nguyên tắc ngăn lây nhiễm cho người bệnh qua kim, bơm tiêm, lọ thuốc và dịch truyền.',
    ['Nêu được nguyên tắc dùng một lần', 'Sử dụng đúng lọ đơn liều, đa liều và dịch truyền'],
    ['Thực hành tiêm an toàn là một phần của Phòng ngừa chuẩn. Dùng kỹ thuật vô khuẩn để tránh nhiễm bẩn dụng cụ tiêm vô khuẩn.',
      ['Không dùng một bơm tiêm cho nhiều người bệnh, kể cả khi đã thay kim', 'Kim và bơm tiêm là đồ vô khuẩn dùng một lần', 'Bộ dây truyền, túi dịch chỉ dùng cho một người bệnh; bơm tiêm đã nối vào hệ thống truyền được coi là nhiễm bẩn', 'Ưu tiên lọ đơn liều; không chia lọ hoặc ống đơn liều cho nhiều người và không gộp phần thừa', 'Nếu phải dùng lọ đa liều, cả kim và bơm tiêm đâm vào lọ phải vô khuẩn', 'Không để lọ đa liều tại khu vực điều trị trực tiếp; bỏ khi nghi ngờ mất vô khuẩn', 'Không dùng một chai hay túi dịch truyền làm nguồn chung cho nhiều người bệnh']]),
  waste: lesson('Concept', 'Chất thải y tế và nguy cơ', 'Health-care waste', 'waste', 'Types of waste; health risks',
    'Phân loại chất thải y tế và các nguy cơ, đặc biệt là vật sắc nhọn.',
    ['Kể được các nhóm chất thải', 'Nêu nguy cơ của tổn thương do kim'],
    ['Theo WHO, khoảng 85% chất thải từ hoạt động y tế là chất thải thông thường; 15% còn lại là nguy hại (lây nhiễm, hóa học hoặc phóng xạ).',
      { h: 'Các nhóm' },
      ['Lây nhiễm', 'Giải phẫu', 'Sắc nhọn: kim, bơm tiêm gắn kim, dao mổ, thủy tinh vỡ', 'Hóa học', 'Dược phẩm và thuốc gây độc tế bào', 'Phóng xạ', 'Thông thường, không nguy hại'],
      { h: 'Nguy cơ từ kim' },
      'WHO ước tính một tổn thương do kim đã dùng cho người bệnh nguồn có nhiễm mang nguy cơ lây khoảng 30% với viêm gan B, 1,8% với viêm gan C và 0,3% với HIV.']),
  cleaning: lesson('Procedure', 'Làm sạch dụng cụ y tế', 'Cleaning of instruments', 'cleaning', 'Cleaning',
    'Làm sạch kỹ là bước bắt buộc trước khử khuẩn mức độ cao và tiệt khuẩn.',
    ['Giải thích vì sao phải làm sạch trước', 'Phân biệt làm sạch thủ công và bằng máy'],
    ['Làm sạch là loại bỏ vật lạ (đất bẩn, chất hữu cơ) khỏi dụng cụ, thường bằng nước với chất tẩy rửa hoặc enzym. Chất hữu cơ và vô cơ còn bám làm giảm hiệu quả khử khuẩn mức độ cao và tiệt khuẩn.',
      ['Ngâm sơ hoặc tráng dụng cụ phẫu thuật để máu không khô lại', 'Làm sạch thủ công cần ma sát (cọ rửa) và dòng dịch qua lòng ống', 'Máy rửa: mở hết khớp, tránh xếp chồng, tháo rời tối đa', 'Dung dịch enzym không phải là chất khử khuẩn, phải dùng đúng hướng dẫn và tráng sạch']]),
  disinfection: lesson('Concept', 'Khử khuẩn và tiệt khuẩn', 'Disinfection and sterilization', 'intro', 'Definition of Terms',
    'Phân biệt tiệt khuẩn, khử khuẩn và các yếu tố ảnh hưởng đến hiệu quả.',
    ['Định nghĩa tiệt khuẩn và khử khuẩn', 'Kể các yếu tố ảnh hưởng hiệu quả'],
    ['Tiệt khuẩn là quá trình tiêu diệt hoặc loại bỏ mọi dạng sống của vi sinh vật, bằng phương pháp vật lý hoặc hóa học, ví dụ hơi nước dưới áp lực, nhiệt khô, khí EtO.',
      'Khử khuẩn loại bỏ nhiều hoặc tất cả vi sinh vật gây bệnh trên đồ vật, trừ bào tử vi khuẩn. Khử khuẩn không đồng nghĩa với tiệt khuẩn.',
      { h: 'Yếu tố ảnh hưởng' },
      ['Dụng cụ đã được làm sạch trước đó hay chưa', 'Lượng chất hữu cơ, vô cơ và mức độ nhiễm vi sinh vật', 'Nồng độ và thời gian tiếp xúc với hóa chất', 'Cấu tạo dụng cụ (khe, khớp, lòng ống) và màng sinh học', 'Nhiệt độ, pH và đôi khi độ ẩm']]),
  spaulding: lesson('Concept', 'Phân loại dụng cụ theo Spaulding', 'Spaulding classification', 'spaulding', 'Critical, semicritical and noncritical items',
    'Mức xử lý dụng cụ được chọn theo nguy cơ nhiễm khuẩn khi sử dụng.',
    ['Phân loại dụng cụ thiết yếu, bán thiết yếu, không thiết yếu', 'Chọn mức xử lý tương ứng'],
    [{ h: 'Dụng cụ thiết yếu' }, 'Đi vào mô vô khuẩn hoặc hệ mạch, nguy cơ cao: phải vô khuẩn. Ví dụ dụng cụ phẫu thuật, ống thông tim và ống thông tiểu, vật liệu cấy ghép.',
      { h: 'Dụng cụ bán thiết yếu' }, 'Tiếp xúc niêm mạc hoặc da không nguyên vẹn: tối thiểu khử khuẩn mức độ cao. Ví dụ thiết bị hô hấp, gây mê, một số ống nội soi, lưỡi đèn đặt nội khí quản.',
      { h: 'Dụng cụ không thiết yếu' }, 'Chỉ tiếp xúc da nguyên vẹn: khử khuẩn mức độ thấp. Ví dụ bao đo huyết áp, thành giường.',
      'Mọi mức khử khuẩn cao hoặc tiệt khuẩn đều cần làm sạch kỹ trước.']),
  amr: lesson('Concept', 'Kháng thuốc kháng vi sinh vật', 'Antimicrobial resistance', 'amr', 'Key facts; overview',
    'Vi sinh vật không còn đáp ứng thuốc, làm nhiễm khuẩn khó hoặc không thể điều trị.',
    ['Định nghĩa kháng thuốc', 'Nêu nguyên nhân thúc đẩy'],
    ['Kháng thuốc xảy ra khi vi khuẩn, vi rút, nấm và ký sinh trùng không đáp ứng với thuốc kháng vi sinh vật. Hậu quả là tăng nguy cơ lây lan, bệnh nặng, tàn tật và tử vong.',
      'Theo WHO, kháng thuốc ở vi khuẩn được ước tính liên quan đến hơn 4,7 triệu ca tử vong toàn cầu năm 2021; khoảng 1 trong 6 nhiễm khuẩn được xét nghiệm xác nhận năm 2023 kháng kháng sinh.',
      { h: 'Yếu tố thúc đẩy' },
      ['Lạm dụng và dùng sai thuốc kháng vi sinh vật', 'Thiếu nước sạch, vệ sinh', 'Phòng ngừa và kiểm soát nhiễm khuẩn chưa đầy đủ', 'Hạn chế tiếp cận vắc xin, chẩn đoán và thuốc', 'Thiếu nhận thức và thực thi quy định']]),
  sepsis: lesson('Disease', 'Nhiễm khuẩn huyết (sepsis)', 'Sepsis', 'sepsis', 'Overview; signs and symptoms; risk; prevention',
    'Tình trạng đe dọa tính mạng do đáp ứng quá mức của cơ thể với nhiễm trùng, gây rối loạn chức năng cơ quan.',
    ['Nhận biết dấu hiệu cảnh báo', 'Xác định nhóm nguy cơ cao'],
    ['Sepsis là tình trạng đe dọa tính mạng khi hệ miễn dịch đáp ứng quá mức với nhiễm trùng, gây rối loạn chức năng cơ quan; có thể dẫn đến sốc, suy đa cơ quan và tử vong nếu không nhận biết sớm. Đây là cấp cứu y khoa.',
      { h: 'Dấu hiệu thường gặp' },
      ['Sốt hoặc hạ thân nhiệt, rét run', 'Lú lẫn', 'Khó thở', 'Da lạnh ẩm, vã mồ hôi', 'Đau hoặc khó chịu dữ dội', 'Mạch nhanh, mạch yếu hoặc huyết áp thấp', 'Tiểu ít'],
      'Ở trẻ em có thể gặp thở nhanh, co giật, da nhợt, li bì, khó đánh thức, lạnh khi chạm.',
      { h: 'Nhóm nguy cơ cao' },
      ['Người cao tuổi, trẻ sơ sinh', 'Phụ nữ mang thai hoặc mới sinh', 'Người bệnh nội trú, hồi sức tích cực', 'Người suy giảm miễn dịch hoặc mắc bệnh mạn tính'],
      'Điều trị hiệu quả nhất khi bắt đầu sớm. Phòng ngừa nhiễm khuẩn và dùng kháng sinh hợp lý giúp giảm nguy cơ.']),
  safety: lesson('Concept', 'An toàn người bệnh', 'Patient safety', 'safety', 'Overview; key facts; factors',
    'Không để xảy ra tổn hại có thể phòng tránh và giảm nguy cơ tổn hại không cần thiết đến mức chấp nhận được.',
    ['Định nghĩa an toàn người bệnh', 'Nêu các nhóm yếu tố gây tổn hại'],
    ['Theo WHO, an toàn người bệnh là không có tổn hại có thể phòng ngừa cho người bệnh và giảm nguy cơ tổn hại không cần thiết liên quan đến chăm sóc y tế đến mức tối thiểu chấp nhận được.',
      'WHO ước tính khoảng 1 trong 10 người bệnh bị tổn hại khi được chăm sóc y tế, và hơn một nửa tổn hại là phòng ngừa được; một nửa trong số đó liên quan đến thuốc.',
      { h: 'Nhóm yếu tố góp phần' },
      ['Hệ thống và tổ chức: quy trình chưa đầy đủ, gián đoạn phối hợp, thiếu nhân lực', 'Công nghệ: lỗi hệ thống thông tin hoặc dùng sai công nghệ', 'Con người: giao tiếp kém, làm việc nhóm chưa hiệu quả, mệt mỏi, thiên kiến nhận thức', 'Yếu tố liên quan người bệnh'],
      'Thường có nhiều yếu tố cùng góp phần trong một sự cố.']),
  harm: lesson('Concept', 'Các nguồn gây tổn hại người bệnh thường gặp', 'Common sources of patient harm', 'safety', 'Common sources of patient harm',
    'Những sự cố có thể gây tổn hại phòng tránh được mà nhân viên y tế cần cảnh giác.',
    ['Kể được các sự cố thường gặp', 'Liên hệ với công việc điều dưỡng'],
    [['Sai sót dùng thuốc', 'Sai sót phẫu thuật', 'Nhiễm khuẩn liên quan chăm sóc y tế', 'Nhiễm khuẩn huyết', 'Sai sót chẩn đoán', 'Người bệnh bị ngã', 'Huyết khối tĩnh mạch', 'Loét tì đè', 'Truyền máu không an toàn', 'Nhận diện sai người bệnh', 'Tiêm không an toàn'],
      'Loét tì đè là tổn thương da hoặc mô mềm do tì đè kéo dài lên một vùng cơ thể. Nhận diện sai người bệnh có thể dẫn đến hậu quả nghiêm trọng, ví dụ phẫu thuật sai vị trí.']),
  falls: lesson('Concept', 'Phòng ngừa té ngã', 'Fall prevention', 'falls', 'Overview; who is at risk; prevention',
    'Yếu tố nguy cơ té ngã và biện pháp phòng ngừa, nhất là ở người cao tuổi.',
    ['Nhận diện yếu tố nguy cơ', 'Đề xuất can thiệp phù hợp theo bối cảnh'],
    ['Té ngã là sự cố khiến một người vô ý nằm xuống nền, sàn hoặc vị trí thấp hơn. Phần lớn không tử vong nhưng có thể gây gãy xương, chấn thương đầu, mất độc lập.',
      { h: 'Yếu tố nguy cơ ở người cao tuổi' },
      ['Suy giảm thăng bằng, sức cơ, dáng đi, thị lực, nhận thức hoặc vận động', 'Thuốc hoặc bệnh gây chóng mặt, tụt huyết áp', 'Cầu thang, ánh sáng, mặt đi không an toàn'],
      { h: 'Tại bệnh viện và cơ sở chăm sóc' },
      'Can thiệp cần phù hợp với tình trạng sức khỏe, mức nguy cơ, môi trường và nhân lực: rà soát thuốc, vận động có giám sát phù hợp, môi trường an toàn, thực hành của nhân viên và đánh giá cá thể.',
      'Chỉ cung cấp thông tin chưa được xem là tương đương với các can thiệp đã chứng minh làm giảm té ngã.']),
  hypertension: lesson('Disease', 'Tăng huyết áp', 'Hypertension', 'hypertension', 'Overview; symptoms; treatment goals',
    'Huyết áp trong mạch máu quá cao, từ 140/90 mmHg trở lên; thường không có triệu chứng.',
    ['Nêu tiêu chuẩn chẩn đoán theo WHO', 'Phân biệt huyết áp tâm thu và tâm trương'],
    ['Huyết áp được ghi bằng hai số. Số tâm thu là áp lực khi tim co bóp; số tâm trương là áp lực khi tim nghỉ giữa hai nhịp.',
      'Theo WHO, chẩn đoán tăng huyết áp khi đo vào hai ngày khác nhau, cả hai ngày đều có huyết áp tâm thu từ 140 mmHg trở lên và/hoặc tâm trương từ 90 mmHg trở lên.',
      'Phần lớn người bị tăng huyết áp không có triệu chứng, nên đo huyết áp là cách để phát hiện.',
      { h: 'Mục tiêu huyết áp theo WHO' },
      ['Đa số người bệnh: dưới 140/90 mmHg', 'Có bệnh tim mạch, đái tháo đường, bệnh thận mạn hoặc nguy cơ tim mạch cao: dưới 130/80 mmHg'],
      { h: 'Yếu tố nguy cơ thay đổi được' },
      ['Ăn nhiều muối, chế độ ăn không lành mạnh', 'Ít vận động', 'Thuốc lá, rượu bia', 'Thừa cân, béo phì']]),
  measure: lesson('Procedure', 'Chuẩn bị và đo huyết áp chính xác', 'Accurate blood pressure measurement', 'pressure', 'Tips for an accurate blood pressure reading; home measurement',
    'Cách chuẩn bị người được đo để kết quả huyết áp chính xác, theo hướng dẫn tự đo của CDC.',
    ['Hướng dẫn người bệnh chuẩn bị trước khi đo', 'Nhận biết yếu tố làm sai lệch kết quả'],
    ['Các bước dưới đây là hướng dẫn của CDC cho người dân đo huyết áp; quy trình lâm sàng tại cơ sở cần theo quy định hiện hành của đơn vị.',
      ['Không ăn uống trong 30 phút trước khi đo', 'Đi tiểu trước khi đo', 'Ngồi tựa lưng ít nhất 5 phút', 'Đặt hai bàn chân trên sàn, không bắt chéo chân', 'Đặt tay trên bàn sao cho bao đo ngang tim ngực', 'Quấn bao đo vừa khít trên cánh tay trần', 'Không nói chuyện khi đang đo', 'Đo ít nhất hai lần, cách nhau 1 đến 2 phút'],
      { h: 'Yếu tố ảnh hưởng' },
      'Lo lắng khi được đo (hội chứng áo choàng trắng), hút thuốc, uống rượu hoặc cà phê, tập thể dục trong 30 phút trước đo, bắt chéo chân hoặc để tay buông thõng có thể làm kết quả cao hơn.']),
  crisis: lesson('Symptom', 'Dấu hiệu cảnh báo khi huyết áp rất cao', 'Warning signs of very high blood pressure', 'hypertension', 'Symptoms',
    'Huyết áp rất cao, thường từ 180/120 mmHg, kèm triệu chứng thì cần được chăm sóc y tế ngay.',
    ['Nhận biết triệu chứng cảnh báo', 'Biết khi nào cần xử trí khẩn'],
    ['Theo WHO, người có huyết áp rất cao (thường từ 180/120 mmHg trở lên) có thể có các triệu chứng sau:',
      ['Đau đầu dữ dội', 'Đau ngực', 'Chóng mặt', 'Khó thở', 'Buồn nôn, nôn', 'Nhìn mờ hoặc thay đổi thị lực', 'Lo âu, lú lẫn', 'Ù tai', 'Chảy máu mũi', 'Rối loạn nhịp tim'],
      'Khi có triệu chứng kèm huyết áp cao, cần tìm chăm sóc y tế ngay. Điều dưỡng và sinh viên phải báo bác sĩ theo quy trình của đơn vị.']),
};

/** [source lesson, relation type code, target lesson, reference] */
export const relations = [
  ['standard', 'ASSOCIATED_WITH', 'transmission', 'transmission'],
  ['contact', 'PART_OF', 'transmission', 'transmission'],
  ['droplet', 'PART_OF', 'transmission', 'transmission'],
  ['airborne', 'PART_OF', 'transmission', 'transmission'],
  ['handTiming', 'PART_OF', 'standard', 'standard'],
  ['injection', 'PART_OF', 'standard', 'injection'],
  ['gloves', 'ASSOCIATED_WITH', 'handTiming', 'hands'],
  ['handTechnique', 'ASSOCIATED_WITH', 'handTiming', 'hands'],
  ['cleaning', 'ASSOCIATED_WITH', 'disinfection', 'cleaning'],
  ['spaulding', 'ASSOCIATED_WITH', 'disinfection', 'spaulding'],
  ['sepsis', 'ASSOCIATED_WITH', 'amr', 'sepsis'],
  ['harm', 'ASSOCIATED_WITH', 'safety', 'safety'],
  ['falls', 'ASSOCIATED_WITH', 'harm', 'safety'],
  ['injection', 'ASSOCIATED_WITH', 'waste', 'waste'],
  ['crisis', 'ASSOCIATED_WITH', 'hypertension', 'hypertension'],
  ['measure', 'ASSOCIATED_WITH', 'hypertension', 'pressure'],
];

// [lesson, prompt, explanation, correct answer, ...wrong answers]
export const quizzes = [
  { title: 'Ôn tập: Vệ sinh tay và găng tay', topic: 'Vệ sinh tay và găng tay', questions: [
    ['handTiming', 'Trường hợp nào phải rửa tay bằng xà phòng và nước?', 'Tay bẩn nhìn thấy được cần rửa bằng xà phòng và nước.', 'Tay bẩn nhìn thấy được', 'Trước khi chạm vào người bệnh, tay sạch', 'Ngay sau khi tháo găng, tay sạch'],
    ['handTechnique', 'Chà tay bằng dung dịch chứa cồn nên kéo dài khoảng bao lâu?', 'Chà khắp bàn tay đến khi khô, khoảng 20 giây.', 'Khoảng 20 giây, đến khi tay khô', 'Khoảng 5 giây rồi lau khô', 'Ít nhất 5 phút'],
    ['gloves', 'Phát biểu nào đúng về găng tay?', 'Găng không thay thế vệ sinh tay.', 'Vẫn phải vệ sinh tay sau khi tháo găng', 'Đã mang găng thì không cần vệ sinh tay', 'Có thể dùng một đôi găng cho nhiều người bệnh'],
  ] },
  { title: 'Ôn tập: Phòng ngừa lây nhiễm', topic: 'Phòng ngừa chuẩn và theo đường lây', questions: [
    ['standard', 'Phòng ngừa chuẩn áp dụng cho ai?', 'Phòng ngừa chuẩn dùng cho mọi người bệnh.', 'Mọi người bệnh', 'Chỉ người bệnh đã xác định nhiễm khuẩn', 'Chỉ người bệnh hồi sức'],
    ['contact', 'Khi vào buồng người bệnh phòng ngừa tiếp xúc và có thể chạm vào môi trường, cần mang gì?', 'Cần áo choàng và găng.', 'Áo choàng và găng', 'Chỉ khẩu trang vải', 'Không cần phương tiện nếu không chạm vào người bệnh'],
    ['airborne', 'Nhân viên y tế dùng loại khẩu trang nào trong phòng ngừa lây qua không khí?', 'Cần N95 trở lên đã thử độ khít.', 'N95 trở lên đã thử độ khít', 'Khẩu trang vải', 'Không cần nếu đứng xa'],
    ['droplet', 'Biện pháp kiểm soát nguồn trong phòng ngừa giọt bắn là gì?', 'Cho người bệnh đeo khẩu trang.', 'Cho người bệnh đeo khẩu trang', 'Mở cửa buồng bệnh', 'Chỉ lau sàn mỗi tuần'],
  ] },
  { title: 'Ôn tập: Dụng cụ và tiêm an toàn', topic: 'Làm sạch, khử khuẩn, tiệt khuẩn', questions: [
    ['spaulding', 'Dụng cụ đi vào mô vô khuẩn cần được xử lý thế nào?', 'Đây là dụng cụ thiết yếu, phải vô khuẩn.', 'Tiệt khuẩn (đảm bảo vô khuẩn)', 'Khử khuẩn mức độ thấp', 'Chỉ rửa nước'],
    ['spaulding', 'Bao đo huyết áp thuộc nhóm nào?', 'Chỉ tiếp xúc da nguyên vẹn nên là dụng cụ không thiết yếu.', 'Không thiết yếu', 'Bán thiết yếu', 'Thiết yếu'],
    ['cleaning', 'Bước nào bắt buộc trước khử khuẩn mức độ cao?', 'Chất bẩn còn lại làm giảm hiệu quả khử khuẩn.', 'Làm sạch kỹ', 'Đóng gói', 'Dán nhãn'],
    ['injection', 'Thay kim nhưng dùng lại bơm tiêm cho người bệnh khác có được không?', 'Không dùng một bơm tiêm cho nhiều người bệnh, kể cả khi thay kim.', 'Không được', 'Được nếu kim mới', 'Được nếu cùng loại thuốc'],
  ] },
  { title: 'Ôn tập: An toàn người bệnh và huyết áp', topic: 'Đo và nhận biết bất thường', questions: [
    ['hypertension', 'Theo WHO, ngưỡng chẩn đoán tăng huyết áp (đo hai ngày khác nhau) là gì?', 'Từ 140 mmHg tâm thu và/hoặc 90 mmHg tâm trương.', '≥140 và/hoặc ≥90 mmHg', '≥120 và/hoặc ≥70 mmHg', '≥180 và ≥120 mmHg'],
    ['measure', 'Trước khi đo huyết áp, người được đo nên ngồi nghỉ ít nhất bao lâu?', 'CDC khuyên ngồi tựa lưng ít nhất 5 phút.', '5 phút', '30 giây', 'Không cần nghỉ'],
    ['crisis', 'Huyết áp từ 180/120 mmHg kèm đau ngực cần làm gì?', 'Cần được chăm sóc y tế ngay.', 'Tìm chăm sóc y tế ngay', 'Chờ đến lần khám định kỳ', 'Uống cà phê rồi đo lại hôm sau'],
    ['safety', 'An toàn người bệnh nhằm điều gì?', 'Ngăn tổn hại phòng ngừa được và giảm nguy cơ không cần thiết.', 'Không để xảy ra tổn hại phòng ngừa được', 'Chỉ giảm chi phí', 'Chỉ rút ngắn thời gian nằm viện'],
  ] },
];

/** Obviously fictional lessons, only for trying the student interface. They contain no medical statements. */
export const demo = {
  specialty: { name: '[DEMO] Thư viện tưởng tượng', description: 'Dữ liệu giả để xem giao diện. Không phải kiến thức y khoa.' },
  reference: { type: 'Other', title: '[DEMO] Nguồn giả — không phải tài liệu thật', publisher: 'Dữ liệu demo MedGraph' },
  lessons: {
    shelf: lesson('Concept', '[DEMO] Kệ sách màu xanh', 'Demo blue shelf', null, null, 'Bài demo hư cấu, không phải kiến thức y khoa.',
      ['Thử đánh dấu và ghi chú'], ['Đây là nội dung hư cấu. Kệ sách màu xanh nằm trong thư viện tưởng tượng và chứa mười cuốn sách không có thật.', { h: 'Thử các chức năng' }, ['Bôi chọn đoạn chữ để đánh dấu', 'Thêm ghi chú', 'Đánh dấu đã hoàn thành']]),
    lamp: lesson('Concept', '[DEMO] Đèn đọc sách', 'Demo reading lamp', null, null, 'Bài demo hư cấu thứ hai, dùng để xem đồ thị tri thức.',
      ['Thử đồ thị tri thức'], ['Đây là nội dung hư cấu. Đèn đọc sách được đặt cạnh kệ sách màu xanh trong câu chuyện này.']),
  },
  relation: ['lamp', 'ASSOCIATED_WITH', 'shelf'],
  quiz: { title: '[DEMO] Trắc nghiệm thử giao diện', topic: '[DEMO] Phòng đọc', questions: [
    ['shelf', '[DEMO] Trong câu chuyện hư cấu, kệ sách màu gì?', 'Bài demo viết là màu xanh.', 'Xanh', 'Đỏ', 'Vàng'],
  ] },
  curriculum: { '[DEMO] Môn thử': { '[DEMO] Chương thử': { '[DEMO] Phòng đọc': ['shelf', 'lamp'] } } },
};
