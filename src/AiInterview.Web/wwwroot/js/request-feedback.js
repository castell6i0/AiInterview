(() => {
    'use strict';
    const waitMessage = seconds => `Bạn thao tác hơi nhanh, vui lòng chờ ${Math.max(1, Math.ceil(seconds))} giây rồi thử lại. Nội dung đang nhập vẫn được giữ.`;
    function retrySeconds(response, body = {}, now = Date.now()) {
        const header = response.headers?.get('Retry-After');
        const seconds = header && /^\d+(?:\.\d+)?$/.test(header.trim()) ? Number(header)
            : header ? (Date.parse(header) - now) / 1000 : NaN;
        const fallback = Number(body.retryAfterSeconds);
        return Math.max(1, Math.ceil(Number.isFinite(seconds) && seconds >= 0 ? seconds
            : Number.isFinite(fallback) && fallback > 0 ? fallback : 60));
    }
    async function responseError(response, fallback) {
        let body = {};
        try { body = await response.json() || {}; } catch { /* Never show a raw HTML error page. */ }
        const error = new Error(response.status === 429 ? waitMessage(retrySeconds(response, body))
            : typeof body.message === 'string' ? body.message : fallback);
        error.status = response.status;
        error.code = response.status === 429 ? 'rate_limited' : body.code;
        error.feature = body.feature;
        error.actionUrl = body.actionUrl; error.actionText = body.actionText; error.newTab = body.newTab;
        if (response.status === 429) error.retryAfterSeconds = retrySeconds(response, body);
        return error;
    }
    const isLocal = url => typeof url === 'string' && url.startsWith('/') && !url.startsWith('//') && !url.includes('\\');
    // Progressive enhancement: credentials/files stay in the current form on rejection, never in browser storage.
    const groups = new Map();
    function enhanceForm(form) {
        const groupName = form.dataset.rateGroup || form.action;
        if (!groups.has(groupName)) groups.set(groupName, { until: 0, timer: null, forms: [] });
        const group = groups.get(groupName);
        const buttons = [...form.querySelectorAll('button[type="submit"], input[type="submit"]')];
        const disabled = new Map(buttons.map(button => [button, button.disabled]));
        const areas = [...form.querySelectorAll('textarea')];
        const locked = new Map(areas.map(area => [area, area.readOnly]));
        const message = document.createElement('p');
        const warn = () => { message.className = 'alert alert-warning mt-3 mb-0'; };
        warn(); message.hidden = true;
        message.setAttribute('role', 'status'); message.setAttribute('aria-live', 'polite');
        form.append(message);
        const state = { form, message, buttons, disabled, warn, busy: false };
        group.forms.push(state);
        function refresh() {
            const remaining = Math.max(0, Math.ceil((group.until - Date.now()) / 1000));
            group.forms.forEach(item => {
                item.buttons.forEach(button => { button.disabled = item.busy || remaining > 0 || item.disabled.get(button); });
                if (remaining > 0) { item.warn(); item.message.hidden = false; item.message.textContent = waitMessage(remaining); }
                else if (group.until) { item.message.hidden = false; item.message.textContent = 'Bạn có thể bấm thử lại. Nội dung đang nhập vẫn được giữ.'; }
            });
            clearTimeout(group.timer);
            if (remaining > 0) group.timer = setTimeout(refresh, 1000);
        }
        function lock(on) { areas.forEach(area => { area.readOnly = on || locked.get(area); }); }
        form.addEventListener('submit', async event => {
            if (event.defaultPrevented) return;
            event.preventDefault();
            if (state.busy || group.until > Date.now()) { refresh(); return; }
            const data = new FormData(form);
            if (event.submitter?.name) data.append(event.submitter.name, event.submitter.value);
            state.busy = true; group.until = 0; form.setAttribute('aria-busy', 'true'); refresh(); pending(true, event.submitter); lock(true);
            message.className = 'alert alert-info mt-3 mb-0';
            message.hidden = false; message.textContent = form.dataset.busyText || 'Đang xử lý, vui lòng chờ…';
            const controller = new AbortController();
            const timeout = setTimeout(() => controller.abort(), (Number(form.dataset.timeoutSeconds) || 90) * 1000);
            try {
                const response = await fetch(form.action, { method: 'POST', credentials: 'same-origin',
                    headers: { Accept: 'application/json', 'X-Requested-With': 'XMLHttpRequest' }, body: data, signal: controller.signal });
                if (!response.ok) throw await responseError(response, 'Chưa thực hiện được thao tác. Nội dung đang nhập vẫn được giữ; hãy thử lại.');
                if (response.redirected) throw new Error('Phiên đăng nhập có thể đã hết. Hãy mở đăng nhập trong tab khác rồi thử lại; nội dung tại đây vẫn được giữ.');
                const result = await response.json();
                const target = result.redirectUrl;
                if (!isLocal(target)) throw new Error('Chưa nhận được kết quả hợp lệ. Hãy kiểm tra lại trang trước khi gửi lại.');
                window.location.assign(target);
            } catch (error) {
                pending(false, event.submitter); warn();
                if (error.code === 'rate_limited') group.until = Date.now() + error.retryAfterSeconds * 1000;
                message.hidden = false;
                message.textContent = error.name === 'AbortError' ? 'Yêu cầu mất nhiều thời gian. Nội dung vẫn được giữ; hãy kiểm tra lại trạng thái trước khi gửi lại.'
                    : error.message || 'Chưa kết nối được. Nội dung vẫn được giữ; hãy thử lại.';
                if (isLocal(error.actionUrl) && error.actionText) {
                    const link = document.createElement('a');
                    link.className = 'btn btn-secondary btn-sm ms-2'; link.href = error.actionUrl; link.textContent = error.actionText;
                    if (error.newTab) { link.target = '_blank'; link.rel = 'noopener'; }
                    message.append(link);
                }
                form.dispatchEvent?.(new Event('requestfailed'));
            } finally {
                clearTimeout(timeout); state.busy = false; form.removeAttribute('aria-busy'); lock(false); refresh();
            }
        });
        window.addEventListener('pageshow', event => {
            if (event.persisted) { state.busy = false; form.removeAttribute('aria-busy'); lock(false); refresh(); }
        });
    }
    // Waiting feedback for ordinary navigation: 2px top bar on internal links and full-page form posts.
    const bar = document.body ? document.getElementById('navProgress') : null;
    let linkTimer = 0;
    function pending(on, button) {
        bar?.classList.toggle('is-active', on);
        button?.classList?.toggle('is-loading', on); // test doubles have no classList
    }
    if (bar) {
        document.addEventListener('click', event => {
            const link = event.target.closest?.('a[href]');
            if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
            if ((link.target && link.target !== '_self') || link.hasAttribute('download') || link.origin !== location.origin) return;
            if (link.pathname === location.pathname && link.search === location.search && link.hash) return;
            pending(true);
            // A file download (e.g. CSV export) never unloads the page; drop the bar after a while.
            clearTimeout(linkTimer); linkTimer = setTimeout(() => pending(false), 8000);
        });
        // Form-level handlers (data-confirm, AJAX forms above) run first and cancel when they take over.
        document.addEventListener('submit', event => { if (!event.defaultPrevented) pending(true, event.submitter); });
        window.addEventListener('pageshow', () => {
            pending(false);
            document.querySelectorAll('.btn.is-loading').forEach(button => button.classList.remove('is-loading'));
        });
    }
    window.InterviewRequests = { waitMessage, retrySeconds, responseError, enhanceForm };
    document.querySelectorAll('form[data-preserve-on-limit]').forEach(enhanceForm);
})();
