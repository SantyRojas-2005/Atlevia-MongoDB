$(function () {
    // 1. Filtro dinámico Origen -> Destino en Home y Buscar
    $(document).on("change", "select[data-origen-selector]", function () {
        var origen = $(this).val();
        var targetSelector = $(this).data("destino-target");
        var $destino = $(targetSelector);
        if (!$destino.length) return;

        $.getJSON("/Home/DestinosPorOrigen", { origen: origen }, function (data) {
            $destino.empty();
            if (!data || data.length === 0) {
                $destino.append($("<option>").val("").text("Sin destinos disponibles"));
            } else {
                $.each(data, function (_, item) {
                    $destino.append($("<option>").val(item.value).text(item.text));
                });
            }
        });
    });

    // 2. Mostrar / ocultar contraseña
    $(document).on("click", ".toggle-password", function () {
        var target = $($(this).data("target"));
        if (!target.length) return;
        var isPass = target.attr("type") === "password";
        target.attr("type", isPass ? "text" : "password");
        $(this).text(isPass ? "Ocultar" : "Mostrar");
    });

    // 3. Estado de carga en formularios POST principales (evita doble envío)
    $(document).on("submit", "form[data-disable-on-submit='true']", function () {
        var $btn = $(this).find("button[type='submit']").first();
        var loading = $btn.data("loading-text");
        if (loading) {
            $btn.data("original-text", $btn.text()).text(loading);
        }
        $btn.prop("disabled", true);
    });
});
