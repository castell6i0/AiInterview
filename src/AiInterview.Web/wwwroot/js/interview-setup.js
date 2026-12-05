'use strict';
(() => {
    const form = document.getElementById('createInterviewForm') || document.getElementById('cvInterviewForm');
    if (!form) return;
    const field = name => document.getElementById(name);
    const label = name => field(name)?.selectedOptions?.[0]?.textContent.trim();
    const show = (id, text) => { if (field(id) && text) field(id).textContent = text; };
    const kinds = [
        'Ôn kiến thức chuyên môn qua câu hỏi và tình huống thực tế.',
        'Luyện cách kể một tình huống, hành động của bạn và kết quả đạt được.',
        'Trao đổi về dự án trong CV.',
        'Bám sát yêu cầu công việc. Hãy chọn tin tuyển dụng ở phần cá nhân hóa bên dưới.',
        'Kết hợp câu hỏi chuyên môn và cách xử lý tình huống.',
        'Viết code trong trình soạn thảo và nhận góp ý. Code được AI review, không thực thi.',
        'Câu hỏi bám từng mục trong CV.'
    ];
    function update() {
        const position = field('PositionId');
        if (position?.tagName === 'SELECT') show('summaryPosition', position.value ? label('PositionId') : 'Chưa chọn vị trí');
        if (field('Level')?.tagName === 'SELECT' && field('Language')?.tagName === 'SELECT') show('summaryPreferences', `${label('Level')} · ${label('Language')}`);
        if (field('QuestionCount')?.tagName === 'SELECT') show('summaryCount', label('QuestionCount'));
        show('summaryMode', label('Mode'));
        if (field('modeHelp')) field('modeHelp').textContent = field('Mode')?.value === '1'
            ? 'Bấm microphone để nói, kiểm tra bản chép lời rồi gửi. Bạn luôn có thể chuyển sang gõ.'
            : 'Bạn gõ câu trả lời và gửi khi đã sẵn sàng.';
        const kind = field('Kind');
        if (kind?.tagName === 'SELECT') {
            show('summaryKind', label('Kind'));
            show('kindHelp', kinds[Number(kind.value)] || kinds[0]);
            if (field('JobDescriptionId')) field('JobDescriptionId').required = kind.value === '3';
            if (kind.value === '3' && field('personalization')) field('personalization').open = true;
        }
        const cv = field('CvProfileId');
        if (cv?.tagName === 'SELECT') {
            const option = cv.selectedOptions[0];
            document.querySelectorAll('[data-cv-items]').forEach(items => { items.hidden = items.dataset.cvItems !== cv.value; });
            show('summaryCv', option?.textContent.trim());
            show('summarySource', option?.dataset.source);
            form.dataset.busyText = option?.dataset.analyzed === 'true' ? 'Đang tạo buổi, vui lòng chờ.' : 'Đang phân tích CV rồi tạo buổi, vui lòng giữ trang mở.';
        }
    }
    form.addEventListener('change', update);
    // Keep browser validation messages reachable even if the optional section was collapsed.
    form.addEventListener('invalid', event => {
        if (field('personalization')?.contains(event.target)) field('personalization').open = true;
    }, true);
    update();
})();
