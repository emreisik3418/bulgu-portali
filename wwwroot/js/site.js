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
