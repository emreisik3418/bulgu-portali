// Bulgu formu: açıklama editörü (Quill) ve ürüne göre bileşen listesi.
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

    // ---------- Ürün → Bileşen ----------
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
