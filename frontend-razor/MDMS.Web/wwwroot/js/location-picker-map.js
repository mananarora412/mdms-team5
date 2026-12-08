(() => {
    const LEAFLET_STYLE_ID = "mdms-leaflet-style";
    const LEAFLET_SCRIPT_ID = "mdms-leaflet-script";
    const DEFAULT_CENTER = [12.9716, 77.5946];

    const ensureLeaflet = () => {
        if (window.L) return Promise.resolve(window.L);
        if (window.mdmsLeafletLoader) return window.mdmsLeafletLoader;

        if (!document.getElementById(LEAFLET_STYLE_ID)) {
            const link = document.createElement("link");
            link.id = LEAFLET_STYLE_ID;
            link.rel = "stylesheet";
            link.href = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.css";
            document.head.appendChild(link);
        }

        window.mdmsLeafletLoader = new Promise((resolve, reject) => {
            let script = document.getElementById(LEAFLET_SCRIPT_ID);
            const shouldAppend = !script;
            if (!script) {
                script = document.createElement("script");
                script.id = LEAFLET_SCRIPT_ID;
                script.async = true;
                script.src = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.js";
            }
            script.addEventListener("load", () => {
                if (window.L) resolve(window.L);
                else reject(new Error("Map library failed to initialize."));
            }, { once: true });
            script.addEventListener("error", () => {
                script?.remove();
                reject(new Error("Map library could not be loaded."));
            }, { once: true });
            if (shouldAppend) document.head.appendChild(script);
        }).catch((err) => {
            window.mdmsLeafletLoader = undefined;
            throw err;
        });

        return window.mdmsLeafletLoader;
    };

    const extractLocationParts = (result) => {
        const addr = result?.address;
        const locality = addr?.suburb || addr?.neighbourhood || addr?.town || addr?.village;
        const city = addr?.city || addr?.state_district || addr?.state;
        const parts = [locality, city].filter((v, idx, arr) => Boolean(v) && arr.indexOf(v) === idx);
        const location = parts.length > 0
            ? parts.join(", ")
            : (result?.display_name || "").split(",").slice(0, 2).map((s) => s.trim()).filter(Boolean).join(", ");
        const rawPostcode = (addr?.postcode || "").replace(/\D/g, "");
        const pincode = rawPostcode.length === 6 ? rawPostcode : "";
        return { location, pincode };
    };

    document.querySelectorAll("[data-mdms-location-picker]").forEach((root) => {
        const latInput = document.getElementById(root.dataset.latInputId || "");
        const lngInput = document.getElementById(root.dataset.lngInputId || "");
        const locationInput = document.getElementById(root.dataset.locationInputId || "");
        const pincodeInput = document.getElementById(root.dataset.pincodeInputId || "");

        const searchInput = root.querySelector("[data-location-search]");
        const resultsList = root.querySelector("[data-location-results]");
        const statusEl = root.querySelector("[data-location-status]");
        const mapEl = root.querySelector("[data-location-map]");
        if (!mapEl) return;

        let map = null;
        let marker = null;
        let searchAbort = null;
        let reverseAbort = null;
        let debounceTimer = null;

        const parseCoords = () => {
            const lat = Number(latInput?.value);
            const lng = Number(lngInput?.value);
            if (
                latInput?.value?.trim() &&
                lngInput?.value?.trim() &&
                Number.isFinite(lat) &&
                Number.isFinite(lng) &&
                lat >= -90 && lat <= 90 &&
                lng >= -180 && lng <= 180
            ) {
                return [lat, lng];
            }
            return null;
        };

        const applySelection = ({ lat, lng, location, pincode }) => {
            if (latInput && Number.isFinite(lat)) latInput.value = lat.toFixed(6);
            if (lngInput && Number.isFinite(lng)) lngInput.value = lng.toFixed(6);
            if (locationInput && location) locationInput.value = location;
            if (pincodeInput && pincode) pincodeInput.value = pincode;
        };

        const reverseGeocode = async (lat, lng) => {
            reverseAbort?.abort();
            reverseAbort = new AbortController();
            if (statusEl) statusEl.textContent = "Resolving address...";
            try {
                const url = `https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}&addressdetails=1`;
                const res = await fetch(url, { headers: { Accept: "application/json" }, signal: reverseAbort.signal });
                if (!res.ok) throw new Error("Reverse geocoding failed");
                const data = await res.json();
                const { location, pincode } = extractLocationParts(data);
                applySelection({ lat, lng, location, pincode });
                if (statusEl) statusEl.textContent = location ? `Selected: ${location}` : "";
            } catch (err) {
                if (err && err.name === "AbortError") return;
                if (statusEl) statusEl.textContent = "";
            }
        };

        const setMarker = (L, lat, lng, shouldZoom = true) => {
            if (!map) return;
            if (!marker) {
                marker = L.marker([lat, lng], { draggable: true }).addTo(map);
                marker.on("dragend", () => {
                    const pos = marker.getLatLng();
                    applySelection({ lat: pos.lat, lng: pos.lng });
                    void reverseGeocode(pos.lat, pos.lng);
                });
            } else {
                marker.setLatLng([lat, lng]);
            }
            if (shouldZoom) {
                map.setView([lat, lng], 14);
            }
        };

        const initOrSyncMap = async () => {
            try {
                const L = await ensureLeaflet();
                const coords = parseCoords();
                if (!map) {
                    map = L.map(mapEl, { scrollWheelZoom: false }).setView(coords || DEFAULT_CENTER, coords ? 13 : 5);
                    L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
                        maxZoom: 19,
                        attribution: "&copy; OpenStreetMap contributors",
                    }).addTo(map);
                    map.on("click", (e) => {
                        setMarker(L, e.latlng.lat, e.latlng.lng, false);
                        applySelection({ lat: e.latlng.lat, lng: e.latlng.lng });
                        void reverseGeocode(e.latlng.lat, e.latlng.lng);
                    });
                }
                if (coords) {
                    setMarker(L, coords[0], coords[1], true);
                } else {
                    if (marker && map) {
                        map.removeLayer(marker);
                        marker = null;
                    }
                    map.setView(DEFAULT_CENTER, 5);
                }
                setTimeout(() => map?.invalidateSize(), 150);
            } catch (err) {
                if (statusEl) statusEl.textContent = err instanceof Error ? err.message : "Map could not be loaded.";
            }
        };

        const clearResults = () => {
            if (resultsList) {
                resultsList.replaceChildren();
                resultsList.hidden = true;
            }
        };

        const renderResults = (items) => {
            if (!resultsList) return;
            resultsList.replaceChildren();
            if (!items || items.length === 0) {
                resultsList.hidden = true;
                if (statusEl) statusEl.textContent = "No matching locations found.";
                return;
            }
            if (statusEl) statusEl.textContent = "";
            items.forEach((item) => {
                const li = document.createElement("li");
                const btn = document.createElement("button");
                btn.type = "button";
                btn.className = "location-picker-result-btn";
                btn.textContent = item.display_name;
                btn.addEventListener("click", async () => {
                    const lat = Number(item.lat);
                    const lng = Number(item.lon);
                    if (!Number.isFinite(lat) || !Number.isFinite(lng)) return;
                    const { location, pincode } = extractLocationParts(item);
                    applySelection({ lat, lng, location, pincode });
                    if (searchInput) searchInput.value = item.display_name;
                    clearResults();
                    if (statusEl) statusEl.textContent = location ? `Selected: ${location}` : "";
                    const L = await ensureLeaflet();
                    setMarker(L, lat, lng, true);
                });
                li.append(btn);
                resultsList.append(li);
            });
            resultsList.hidden = false;
        };

        searchInput?.addEventListener("input", () => {
            window.clearTimeout(debounceTimer);
            searchAbort?.abort();
            const q = searchInput.value.trim();
            if (q.length < 3) {
                clearResults();
                if (statusEl) statusEl.textContent = "";
                return;
            }
            debounceTimer = window.setTimeout(async () => {
                searchAbort = new AbortController();
                if (statusEl) statusEl.textContent = "Searching...";
                try {
                    const url = `https://nominatim.openstreetmap.org/search?format=jsonv2&addressdetails=1&limit=5&q=${encodeURIComponent(q)}`;
                    const res = await fetch(url, { headers: { Accept: "application/json" }, signal: searchAbort.signal });
                    if (!res.ok) throw new Error("Location search failed.");
                    const data = await res.json();
                    renderResults(Array.isArray(data) ? data : []);
                } catch (err) {
                    if (err && err.name === "AbortError") return;
                    clearResults();
                    if (statusEl) statusEl.textContent = "Location search failed. Please try again.";
                }
            }, 450);
        });

        [latInput, lngInput].forEach((input) => {
            input?.addEventListener("change", () => {
                void initOrSyncMap();
            });
        });

        root.addEventListener("mdms:locationpickersync", () => {
            if (searchInput) searchInput.value = "";
            clearResults();
            if (statusEl) statusEl.textContent = "";
            void initOrSyncMap();
        });
    });
})();
