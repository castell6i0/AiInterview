(() => {
    'use strict';
    document.getElementById('result')?.focus();
    const form = document.getElementById('practiceForm');
    if (!form) return;
    const answer = document.getElementById('practiceAnswer'), count = document.getElementById('practiceCount'), error = document.getElementById('practiceError');
    const limit = answer.maxLength;
    let saved = answer.value, before = saved;
    function refresh() {
        const left = limit - answer.value.length;
        count.textContent = left < 500 ? `Còn ${left} ký tự` : `${answer.value.length.toLocaleString('vi-VN')} / ${limit.toLocaleString('vi-VN')} ký tự`;
    }
    function showError(text) {
        error.textContent = text;
        if (text) answer.setAttribute('aria-invalid', 'true'); else answer.removeAttribute('aria-invalid');
    }
    form.noValidate = true;
    answer.addEventListener('input', () => { refresh(); showError(''); });
    form.addEventListener('submit', event => {
        if (!answer.value.trim()) { event.preventDefault(); showError('Nhập câu trả lời trước khi nộp.'); answer.focus(); return; }
        if (answer.value.length > limit) { event.preventDefault(); showError('Câu trả lời tối đa 20.000 ký tự.'); answer.focus(); return; }
        showError('');
        before = saved; saved = answer.value;
    }, true);
    form.addEventListener('requestfailed', () => { saved = before; });
    window.addEventListener('beforeunload', event => { if (answer.value !== saved) event.preventDefault(); });
    refresh();
})();
