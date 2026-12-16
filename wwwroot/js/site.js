// Sorumlu alanı için Active Directory'de isimle arama (datalist otomatik tamamlama).
document.querySelectorAll('input[data-user-search]').forEach(function (input) {
    var list = document.getElementById(input.getAttribute('list'));
    var url = input.getAttribute('data-user-search');
    var timer;

    input.addEventListener('input', function () {
        clearTimeout(timer);
        var q = input.value.trim();
        if (q.length < 2 || q.indexOf('\\') >= 0) return;

        timer = setTimeout(async function () {
            try {
                var res = await fetch(url + '?q=' + encodeURIComponent(q), { credentials: 'same-origin' });
                if (!res.ok) return;
                var users = await res.json();
                list.innerHTML = '';
                users.forEach(function (u) {
                    var opt = document.createElement('option');
                    opt.value = u.userName;
                    opt.label = u.displayName + (u.email ? ' – ' + u.email : '');
                    opt.textContent = opt.label;
                    list.appendChild(opt);
                });
            } catch (e) { /* arama başarısızsa elle giriş yapılabilir */ }
        }, 300);
    });
});

// Açıklamadaki görsele tıklayınca tam boyutunu yeni sekmede aç.
document.querySelectorAll('.rich-view img').forEach(function (img) {
    img.addEventListener('click', function () { window.open(img.src, '_blank'); });
});

// Mobilde sol menüyü aç/kapat
(function () {
    var btn = document.querySelector('[data-sidebar-toggle]');
    var bar = document.getElementById('sidebar');
    if (!btn || !bar) return;
    btn.addEventListener('click', function (e) {
        e.stopPropagation();
        var open = bar.classList.toggle('show');
        btn.setAttribute('aria-expanded', open);
    });
    document.addEventListener('click', function (e) {
        if (bar.classList.contains('show') && !bar.contains(e.target)) {
            bar.classList.remove('show');
            btn.setAttribute('aria-expanded', 'false');
        }
    });
})();

// Bulgu listesi: sütun başlığı filtreleri
(function () {
    var form = document.getElementById('filterForm');
    if (!form) return;
    var menus = document.querySelectorAll('details.col-filter');

    // Boş alanları adrese yazma (?q=&type=... yerine yalnızca seçilenler)
    form.addEventListener('formdata', function (e) {
        Array.from(e.formData.entries()).forEach(function (kv) {
            if (!kv[1]) e.formData.delete(kv[0]);
        });
    });

    function place(menu) {
        var panel = menu.querySelector('.col-filter-panel');
        var r = menu.querySelector('summary').getBoundingClientRect();
        var w = panel.offsetWidth;
        var left = Math.min(r.left, window.innerWidth - w - 12);
        panel.style.left = Math.max(12, left) + 'px';
        panel.style.top = (r.bottom + 6) + 'px';
        panel.style.maxHeight = (window.innerHeight - r.bottom - 24) + 'px';
        panel.style.overflowY = 'auto';
    }

    menus.forEach(function (menu) {
        menu.addEventListener('toggle', function () {
            if (!menu.open) return;
            menus.forEach(function (m) { if (m !== menu) m.open = false; });
            place(menu);
            var first = menu.querySelector('input[type=search], input:checked, input, select');
            if (first) first.focus({ preventScroll: true });
        });
    });

    // Seçim yapılınca listeyi hemen yenile
    document.querySelectorAll('[data-autosubmit]').forEach(function (el) {
        el.addEventListener('change', function () { form.requestSubmit ? form.requestSubmit() : form.submit(); });
    });

    // Arama kutusunda Enter
    document.querySelectorAll('.col-filter input[type=search][form=filterForm]').forEach(function (el) {
        el.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); form.requestSubmit ? form.requestSubmit() : form.submit(); } });
    });

    // Uzun kişi listesinde süzme
    document.querySelectorAll('[data-option-filter]').forEach(function (box) {
        box.addEventListener('input', function () {
            var q = box.value.toLocaleLowerCase('tr-TR');
            box.closest('.col-filter-panel').querySelectorAll('.opt-scroll .opt').forEach(function (o) {
                o.hidden = q && o.textContent.toLocaleLowerCase('tr-TR').indexOf(q) < 0;
            });
        });
    });

    // Dışarı tıklayınca, Esc'e basınca, kaydırınca kapat
    function closeAll() { menus.forEach(function (m) { m.open = false; }); }
    document.addEventListener('click', function (e) { if (!e.target.closest('details.col-filter')) closeAll(); });
    document.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape') return;
        var open = document.querySelector('details.col-filter[open]');
        if (open) { open.open = false; open.querySelector('summary').focus(); }
    });
    window.addEventListener('resize', closeAll);
    var scroller = document.querySelector('.table-responsive');
    if (scroller) scroller.addEventListener('scroll', closeAll);
    window.addEventListener('scroll', function () {
        var open = document.querySelector('details.col-filter[open]');
        if (open) place(open);
    }, { passive: true });
})();
