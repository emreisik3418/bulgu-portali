// Bulgu formu: açıklama editörü (Quill) ve sayfaya göre bileşen listesi, sorumlu seçimi.
(function () {
    // ---------- Açıklama editörü ----------
    document.querySelectorAll('.rich-field').forEach(function (field) {
        var input = field.querySelector('input[type=hidden]');
        var holder = field.querySelector('.rich-editor');
        if (!input || !holder || typeof Quill === 'undefined') return;

        var quill = new Quill(holder, {
            theme: 'snow',
            placeholder: 'Bulguyu açıklayın; ekran görüntülerini Ctrl+V ile yapıştırabilirsiniz…',
            modules: {
                toolbar: [
                    [{ header: [1, 2, 3, false] }],
                    ['bold', 'italic', 'underline', 'strike'],
                    [{ color: [] }, { background: [] }],
                    [{ list: 'ordered' }, { list: 'bullet' }],
                    [{ align: [] }],
                    ['link', 'image'],
                    ['clean']
                ],
                // Yapıştırılan/sürüklenen görseller base64 olarak eklenir; sunucu kaydederken dosyaya çevirir.
                uploader: { mimetypes: ['image/png', 'image/jpeg', 'image/gif', 'image/webp'] }
            }
        });

        // Kayıtlı içeriği (veya hata sonrası geri gelen içeriği) yükle.
        if (input.value) {
            quill.setContents(quill.clipboard.convert({ html: input.value }), 'silent');
        }

        // Görsele tıklayınca büyük hâlini yeni sekmede aç (yalnızca kayıtlı görseller).
        quill.root.addEventListener('dblclick', function (e) {
            if (e.target.tagName === 'IMG' && e.target.src.indexOf('data:') !== 0) window.open(e.target.src, '_blank');
        });

        var form = field.closest('form');
        form.addEventListener('submit', function () {
            var empty = quill.getText().trim().length === 0 && !quill.root.querySelector('img');
            input.value = empty ? '' : quill.root.innerHTML;
        });
    });

    // ---------- Sorumlular: gruptan çoklu seçim ----------
    document.querySelectorAll('[data-assignee-picker]').forEach(function (picker) {
        var counter = picker.querySelector('[data-selected-count]');
        var rows = picker.querySelectorAll('.member-row');
        var update = function () { if (counter) counter.textContent = picker.querySelectorAll('.member-row input:checked').length; };
        rows.forEach(function (row) { row.querySelector('input').addEventListener('change', update); });
        var filter = picker.querySelector('[data-member-filter]');
        if (filter) {
            filter.addEventListener('input', function () {
                var q = filter.value.toLocaleLowerCase('tr-TR');
                rows.forEach(function (row) { row.hidden = q && row.dataset.member.toLocaleLowerCase('tr-TR').indexOf(q) < 0; });
            });
            filter.addEventListener('keydown', function (e) { if (e.key === 'Enter') e.preventDefault(); });
        }
    });

    // ---------- Sorumlular: AD'de arayıp ekleme (grup tanımlı değilse) ----------
    document.querySelectorAll('[data-assignee-search]').forEach(function (box) {
        var field = box.getAttribute('data-field');
        var chips = box.querySelector('[data-chips]');
        var input = box.querySelector('input[data-user-search]');
        var list = document.getElementById(input.getAttribute('list'));

        var exists = function (v) {
            return Array.prototype.some.call(chips.querySelectorAll('input[type=hidden]'), function (h) {
                return h.value.toLowerCase() === v.toLowerCase();
            });
        };
        var add = function () {
            var v = input.value.trim();
            if (!v || exists(v)) { input.value = ''; return; }
            var label = v;
            Array.prototype.forEach.call(list.options, function (o) { if (o.value === v && o.label) label = o.label.split(' – ')[0]; });
            var chip = document.createElement('span');
            chip.className = 'chip chip-remove';
            chip.setAttribute('data-chip', '');
            chip.appendChild(document.createTextNode(label + ' '));
            var hidden = document.createElement('input');
            hidden.type = 'hidden'; hidden.name = field; hidden.value = v;
            var x = document.createElement('button');
            x.type = 'button'; x.className = 'chip-x'; x.textContent = '✕';
            x.setAttribute('aria-label', label + ' kişisini çıkar');
            chip.appendChild(hidden); chip.appendChild(x);
            chips.appendChild(chip);
            input.value = '';
            input.focus();
        };
        box.querySelector('[data-add-assignee]').addEventListener('click', add);
        input.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); add(); } });
        chips.addEventListener('click', function (e) {
            var x = e.target.closest('.chip-x');
            if (x) x.closest('[data-chip]').remove();
        });
    });

    // ---------- Sayfa → Bileşen ----------
    var product = document.querySelector('[data-product-select]');
    var component = document.querySelector('[data-component-select]');
    if (product && component) {
        var filter = function () {
            var selected = product.value;
            var anyVisible = false;
            Array.prototype.forEach.call(component.options, function (o) {
                if (!o.value) return; // "Seçin…"
                var show = o.getAttribute('data-product') === selected;
                o.hidden = !show;
                o.disabled = !show;
                if (show) anyVisible = true;
            });
            var current = component.options[component.selectedIndex];
            if (current && current.value && current.disabled) component.value = '';
            component.disabled = !anyVisible;
        };
        product.addEventListener('change', filter);
        filter();
    }
})();
