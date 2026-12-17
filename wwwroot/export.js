(() => {
    "use strict";

    const byId = id => document.getElementById(id);

    function toLocalInputValue(date) {

        const offset =
            date.getTimezoneOffset() * 60000;

        return new Date(
            date.getTime() - offset
        ).toISOString().slice(0, 16);
    }

    function setMessage(text, type = "") {

        const message = byId("export-message");

        message.className = "export-message";

        if (type) {
            message.classList.add(type);
        }

        message.textContent = text;
    }

    async function exportCsv() {

        const button = byId("export-button");

        const kind = byId("export-kind").value;

        const from = new Date(
            byId("export-from").value
        );

        const to = new Date(
            byId("export-to").value
        );

        if (
            Number.isNaN(from.getTime()) ||
            Number.isNaN(to.getTime())
        ) {
            setMessage(
                "Bitte einen gültigen Zeitraum auswählen.",
                "error"
            );

            return;
        }

        if (from >= to) {
            setMessage(
                "Der Beginn muss vor dem Ende liegen.",
                "error"
            );

            return;
        }

        button.disabled = true;

        button.textContent =
            "Export wird erstellt...";

        setMessage(
            "Messwerte werden aus der Datenbank gelesen..."
        );

        try {

            const params = new URLSearchParams({
                kind: kind,
                from: from.toISOString(),
                to: to.toISOString()
            });

            const response = await fetch(
                `/api/export?${params}`,
                {
                    cache: "no-store",
                    signal: AbortSignal.timeout(60000)
                }
            );

            if (!response.ok) {

                let errorMessage =
                    `HTTP-Fehler ${response.status}`;

                try {

                    const error = await response.json();

                    errorMessage =
                        error.error ??
                        error.title ??
                        errorMessage;

                } catch {
                    // Standardfehlermeldung beibehalten
                }

                throw new Error(errorMessage);
            }

            const blob = await response.blob();

            const url = URL.createObjectURL(blob);

            const link = document.createElement("a");

            link.href = url;

            const fromName = from.toISOString()
                .slice(0, 19)
                .replace(/:/g, "-");

            const toName = to.toISOString()
                .slice(0, 19)
                .replace(/:/g, "-");

            link.download =
                `CaritNetworkMonitor_${kind}_` +
                `${fromName}_${toName}_UTC.csv`;

            document.body.appendChild(link);

            link.click();

            link.remove();

            setTimeout(() => {
                URL.revokeObjectURL(url);
            }, 1000);

            setMessage(
                "CSV-Datei erstellt. Download gestartet.",
                "success"
            );

        } catch (error) {

            setMessage(
                `Export fehlgeschlagen: ${error.message}`,
                "error"
            );

            console.error(
                "[CNM] CSV-Export:",
                error
            );

        } finally {

            button.disabled = false;
            button.textContent = "CSV exportieren";
        }
    }

    function initialize() {

        if (!byId("data-export")) {
            return;
        }

        const now = new Date();

        const oneHourAgo = new Date(
            now.getTime() - 60 * 60 * 1000
        );

        byId("export-from").value =
            toLocalInputValue(oneHourAgo);

        byId("export-to").value =
            toLocalInputValue(now);

        byId("export-button")
            .addEventListener(
                "click",
                exportCsv
            );
    }

    if (document.readyState === "loading") {

        document.addEventListener(
            "DOMContentLoaded",
            initialize
        );

    } else {

        initialize();
    }

})();