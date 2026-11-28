(function () {
    var form = document.querySelector("[data-otp]");
    if (!form) return;
    var row = form.querySelector(".otp-digits"), boxes = [].slice.call(form.querySelectorAll(".otp-digit"));
    var error = form.querySelector(".otp-error"), resend = form.querySelector("[data-otp-resend]");
    var token = form.querySelector("input[name=__RequestVerificationToken]").value;
    var busy = false;
    var wait = function (ms) { return new Promise(function (r) { setTimeout(r, ms); }); };
    var post = function (url, body) {
        return fetch(url, { method: "POST", body: body, headers: { RequestVerificationToken: token } })
            .then(function (r) { return r.json(); }).catch(function () { return { ok: false, error: "Mất kết nối. Thử lại." }; });
    };

    // Boxes only mirror the single real input, so an IME commit lands in one field, not a chain of boxes.
    var input = form.elements.code;
    function render() {
        var v = input.value.replace(/\D/g, "").slice(0, 6);
        if (input.value !== v) input.value = v;
        boxes.forEach(function (b, i) {
            b.textContent = v[i] || "";
            b.classList.toggle("is-active", document.activeElement === input && i === Math.min(v.length, 5));
        });
        return v;
    }
    input.addEventListener("input", function (e) { if (!e.isComposing && render().length === 6) submit(); });
    input.addEventListener("compositionend", function () { if (render().length === 6) submit(); });
    input.addEventListener("focus", render);
    input.addEventListener("blur", render);
    // Modal: the login form behind the popup is not reachable by keyboard or screen reader.
    document.querySelectorAll(".auth-card > :not(.otp-backdrop)").forEach(function (el) { el.inert = true; });
    input.focus();

    async function submit() {
        if (busy) return;
        busy = true; error.textContent = "";
        input.readOnly = true;
        // Each digit's distance to the row centre, so they all meet in the middle.
        var mid = row.getBoundingClientRect().left + row.offsetWidth / 2;
        boxes.forEach(function (b, i) {
            var r = b.getBoundingClientRect();
            b.style.setProperty("--dx", mid - (r.left + r.width / 2) + "px");
            b.style.setProperty("--a", i * 60 + "deg");
        });
        row.classList.add("is-gather");
        var result = await Promise.all([post(form.action, new FormData(form)), wait(450)]).then(function (x) { return x[0]; });
        if (result.ok) {
            if (!document.documentElement.classList.contains("motion-off")) {
                row.classList.add("is-logo");
                await wait(650);
                await splash(row.querySelector(".otp-logo .brand-mark"));
                try { sessionStorage.setItem("login-held", "1"); } catch (e) { }
            }
            location.assign(result.redirect);
            return;
        }
        row.classList.remove("is-gather");
        input.value = ""; input.readOnly = false;
        row.classList.remove("is-shake"); void row.offsetWidth; row.classList.add("is-shake");
        error.textContent = result.error;
        input.focus(); render();
        busy = false;
    }
    function splash(mark) {
        var layer = document.createElement("div");
        layer.className = "login-splash";
        layer.innerHTML = '<span class="login-fly"><span class="brand-mark">il</span><span class="login-fly-name">InterviewLab<span class="brand-dot">.</span></span></span>';
        document.body.append(layer);
        document.documentElement.classList.add("vt-login");
        var fly = layer.firstChild, a = mark.getBoundingClientRect(), b = fly.getBoundingClientRect();
        mark.style.visibility = "hidden";
        return fly.animate([
            { transform: "translate(" + (a.left + a.width / 2 - b.left - b.width / 2) + "px," + (a.top + a.height / 2 - b.top - b.height / 2) + "px) scale(" + a.width / b.width + ")" },
            { transform: "none" }
        ], { duration: 700, easing: "cubic-bezier(.65,0,.35,1)" }).finished.then(function () { return wait(250); });
    }
    form.addEventListener("submit", function (e) { e.preventDefault(); submit(); });

    resend.addEventListener("click", async function () {
        resend.disabled = true;
        var result = await post(form.dataset.resend, new FormData());
        error.textContent = result.ok ? "Đã gửi mã mới. Mã cũ không còn dùng được." : result.error;
        for (var s = 60; s > 0; s--) { resend.textContent = "Gửi lại sau " + s + "s"; await wait(1000); }
        resend.textContent = "Gửi lại mã"; resend.disabled = false;
    });
})();
