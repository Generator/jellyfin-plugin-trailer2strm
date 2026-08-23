(function () {
    "use strict";

    const PLUGIN_ID = "cda86c4a-cc3b-411a-8244-df7d8186166d";

    const view = document.getElementById("trailer2strmConfigurationPage");
    if (!view) {
        return;
    }

    let currentConfig = {};
    let librariesCache = [];

    const itemTypes = [
        { key: "EnableMovies", label: "Movies" },
        { key: "EnableSeries", label: "Series" }
    ];

    function buildItemTypeCheckboxes(config) {
        const container = document.getElementById("itemTypeContainer");
        container.innerHTML = "";

        for (const itemType of itemTypes) {
            const label = document.createElement("label");
            label.className = "checkboxContainer";

            const cb = document.createElement("input");
            cb.setAttribute("is", "emby-checkbox");
            cb.type = "checkbox";
            cb.dataset.name = itemType.key;
            cb.checked = config[itemType.key] ?? true;

            const span = document.createElement("span");
            span.textContent = itemType.label;

            label.appendChild(cb);
            label.appendChild(span);
            container.appendChild(label);
        }
    }

    async function loadLibraries() {
        try {
            const libs = await window.ApiClient.getVirtualFolders();
            librariesCache = libs.map(function (l) { return { id: l.ItemId, name: l.Name }; });
            return true;
        } catch (e) {
            console.warn("Trailer2Strm: Failed to load libraries", e);
            librariesCache = [];
            return false;
        }
    }

    function buildLibraryFilter(config) {
        const container = document.getElementById("libraryFilterContainer");
        container.innerHTML = "";

        if (librariesCache.length === 0) {
            container.textContent = "No libraries found";
            return;
        }

        for (const lib of librariesCache) {
            const label = document.createElement("label");
            label.className = "checkboxContainer";

            const cb = document.createElement("input");
            cb.setAttribute("is", "emby-checkbox");
            cb.type = "checkbox";
            cb.dataset.value = lib.id;
            cb.dataset.name = "libraryFilterValue";
            cb.checked = (config.LibraryFilter || []).indexOf(lib.id) !== -1;

            const span = document.createElement("span");
            span.textContent = lib.name;

            label.appendChild(cb);
            label.appendChild(span);
            container.appendChild(label);
        }
    }

    function populate(config) {
        document.getElementById("ddlLibraryFilterMode").value = config.LibraryFilterMode || "OnlySelected";
        document.getElementById("txtApiDelaySeconds").value = config.ApiDelaySeconds ?? 2;
        document.getElementById("txtRefreshTrailerBeforeExpiryHours").value = config.RefreshTrailerBeforeExpiryHours ?? 48;
        document.getElementById("ddlQuality").value = config.Quality || "1080p";
        document.getElementById("chkCreateNoTrailerMarker").checked = config.CreateNoTrailerMarker || false;

        buildItemTypeCheckboxes(config);
        buildLibraryFilter(config);
    }

    function readConfig() {
        const parsedApiDelay = Number.parseInt(
            document.getElementById("txtApiDelaySeconds").value,
            10
        );

        const parsedRefresh = Number.parseInt(
            document.getElementById("txtRefreshTrailerBeforeExpiryHours").value,
            10
        );

        const libraryFilter = Array.prototype.slice.call(
            document.querySelectorAll("#libraryFilterContainer input[data-name=libraryFilterValue]:checked")
        ).map(function (cb) { return cb.dataset.value; });

        const config = {
            LibraryFilter: libraryFilter,
            LibraryFilterMode: document.getElementById("ddlLibraryFilterMode").value,
            EnableMovies: view.querySelector("input[data-name=EnableMovies]").checked,
            EnableSeries: view.querySelector("input[data-name=EnableSeries]").checked,
            CreateNoTrailerMarker: document.getElementById("chkCreateNoTrailerMarker").checked,
            ApiDelaySeconds: Number.isNaN(parsedApiDelay) ? 2 : Math.max(0, parsedApiDelay),
            RefreshTrailerBeforeExpiryHours: Number.isNaN(parsedRefresh) ? 48 : Math.max(0, parsedRefresh),
            Quality: document.getElementById("ddlQuality").value,
            Output: currentConfig.Output || "trailer"
        };

        return config;
    }

    async function init() {
        Dashboard.showLoadingMsg();

        const saveBtn = document.getElementById("saveConfig");
        const saveStatus = document.getElementById("saveStatus");
        saveBtn.disabled = true;
        saveStatus.style.display = "none";

        let configLoaded = false;
        try {
            currentConfig = await window.ApiClient.getPluginConfiguration(PLUGIN_ID);
            configLoaded = true;
        } catch (e) {
            console.error("Trailer2Strm: Failed to load config", e);
            currentConfig = {};
        }

        const librariesLoaded = await loadLibraries();

        if (configLoaded && librariesLoaded) {
            populate(currentConfig);
            saveBtn.disabled = false;
        } else {
            saveStatus.textContent = "Failed to load configuration. Please reload the page.";
            saveStatus.style.color = "red";
            saveStatus.style.display = "inline";
        }

        Dashboard.hideLoadingMsg();
    }

    document.getElementById("saveConfig").addEventListener("click", async function (e) {
        e.preventDefault();

        const saveBtn = document.getElementById("saveConfig");
        const saveStatus = document.getElementById("saveStatus");

        saveBtn.disabled = true;
        saveStatus.textContent = "Saving...";
        saveStatus.style.display = "inline";

        try {
            const configToSave = readConfig();
            await window.ApiClient.updatePluginConfiguration(PLUGIN_ID, configToSave);
            Dashboard.processPluginConfigurationUpdateResult({ Configuration: configToSave });
            saveStatus.textContent = "Changes saved";
            saveStatus.style.color = "green";
        } catch (err) {
            console.error("Trailer2Strm: Failed to save config", err);
            saveStatus.textContent = "Save failed";
            saveStatus.style.color = "red";
        } finally {
            saveBtn.disabled = false;
        }
    });

    view.addEventListener("viewshow", function () {
        init();
    });
})();