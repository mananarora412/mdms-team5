import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Loader2, MapPin, Search } from "lucide-react";

import { Input } from "./ui/input";
import { Label } from "./ui/label";

interface NominatimAddress {
  suburb?: string;
  neighbourhood?: string;
  city?: string;
  town?: string;
  village?: string;
  state_district?: string;
  state?: string;
  postcode?: string;
}

interface NominatimResult {
  place_id: number;
  display_name: string;
  lat: string;
  lon: string;
  address?: NominatimAddress;
}

interface LeafletMarkerLike {
  addTo(map: LeafletMapLike): LeafletMarkerLike;
  setLatLng(latlng: [number, number]): void;
  getLatLng(): { lat: number; lng: number };
  on(event: string, handler: () => void): void;
}

interface LeafletMapLike {
  setView(center: [number, number], zoom: number): LeafletMapLike;
  on(event: string, handler: (e: { latlng: { lat: number; lng: number } }) => void): void;
  invalidateSize(): void;
  remove(): void;
}

interface LeafletGlobal {
  map(el: HTMLElement, opts?: Record<string, unknown>): LeafletMapLike;
  tileLayer(url: string, opts?: Record<string, unknown>): { addTo(map: LeafletMapLike): void };
  marker(latlng: [number, number], opts?: Record<string, unknown>): LeafletMarkerLike;
}

const LEAFLET_STYLE_ID = "mdms-leaflet-style";
const LEAFLET_SCRIPT_ID = "mdms-leaflet-script";
const DEFAULT_CENTER: [number, number] = [12.9716, 77.5946];

function ensureLeafletLoaded(): Promise<LeafletGlobal> {
  const win = window as unknown as { L?: LeafletGlobal; mdmsLeafletLoader?: Promise<LeafletGlobal> };
  if (win.L) return Promise.resolve(win.L);
  if (win.mdmsLeafletLoader) return win.mdmsLeafletLoader;

  if (!document.getElementById(LEAFLET_STYLE_ID)) {
    const link = document.createElement("link");
    link.id = LEAFLET_STYLE_ID;
    link.rel = "stylesheet";
    link.href = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.css";
    document.head.appendChild(link);
  }

  const loader = new Promise<LeafletGlobal>((resolve, reject) => {
    let script = document.getElementById(LEAFLET_SCRIPT_ID) as HTMLScriptElement | null;
    const shouldAppend = !script;
    if (!script) {
      script = document.createElement("script");
      script.id = LEAFLET_SCRIPT_ID;
      script.async = true;
      script.src = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.js";
    }
    script.addEventListener(
      "load",
      () => {
        if (win.L) resolve(win.L);
        else reject(new Error("Map library failed to initialize."));
      },
      { once: true },
    );
    script.addEventListener(
      "error",
      () => {
        script?.remove();
        reject(new Error("Map library could not be loaded."));
      },
      { once: true },
    );
    if (shouldAppend) document.head.appendChild(script);
  });

  win.mdmsLeafletLoader = loader.catch((err: unknown) => {
    win.mdmsLeafletLoader = undefined;
    throw err;
  });
  return win.mdmsLeafletLoader;
}

function extractLocationParts(result: { display_name?: string; address?: NominatimAddress }): {
  location?: string;
  pincode?: string;
} {
  const addr = result.address;
  const locality = addr?.suburb || addr?.neighbourhood || addr?.town || addr?.village;
  const city = addr?.city || addr?.state_district || addr?.state;
  const parts = [locality, city].filter((v, idx, arr): v is string => Boolean(v) && arr.indexOf(v) === idx);
  const location = parts.length > 0
    ? parts.join(", ")
    : result.display_name?.split(",").slice(0, 2).map((s) => s.trim()).join(", ");
  const rawPostcode = addr?.postcode?.replace(/\D/g, "") ?? "";
  const pincode = rawPostcode.length === 6 ? rawPostcode : undefined;
  return { location: location || undefined, pincode };
}

export interface LocationSelection {
  latitude: string;
  longitude: string;
  location?: string;
  pincode?: string;
}

export interface LocationPickerMapProps {
  latitude: string;
  longitude: string;
  onSelectLocation: (selection: LocationSelection) => void;
}

export function LocationPickerMap({ latitude, longitude, onSelectLocation }: LocationPickerMapProps) {
  const { t } = useTranslation();
  const mapContainerRef = useRef<HTMLDivElement>(null);
  const mapInstanceRef = useRef<LeafletMapLike | null>(null);
  const markerRef = useRef<LeafletMarkerLike | null>(null);
  const leafletRef = useRef<LeafletGlobal | null>(null);
  const onSelectRef = useRef(onSelectLocation);
  useEffect(() => {
    onSelectRef.current = onSelectLocation;
  }, [onSelectLocation]);

  const [query, setQuery] = useState("");
  const [results, setResults] = useState<NominatimResult[]>([]);
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [hasSearched, setHasSearched] = useState(false);
  const [mapError, setMapError] = useState<string | null>(null);
  const [reverseStatus, setReverseStatus] = useState<string | null>(null);

  const parsedLat = Number(latitude);
  const parsedLng = Number(longitude);
  const hasValidCoords =
    latitude.trim() !== "" &&
    longitude.trim() !== "" &&
    Number.isFinite(parsedLat) &&
    Number.isFinite(parsedLng) &&
    parsedLat >= -90 &&
    parsedLat <= 90 &&
    parsedLng >= -180 &&
    parsedLng <= 180;

  useEffect(() => {
    let cancelled = false;
    const container = mapContainerRef.current;
    if (!container) return;

    const reverseGeocode = async (lat: number, lng: number, signal: AbortSignal) => {
      try {
        setReverseStatus(t("enterprise.locationPicker.resolvingAddress"));
        const url = `https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}&addressdetails=1`;
        const res = await fetch(url, { headers: { Accept: "application/json" }, signal });
        if (!res.ok) throw new Error("Reverse geocoding failed");
        const data = (await res.json()) as { display_name?: string; address?: NominatimAddress };
        if (signal.aborted) return;
        const { location, pincode } = extractLocationParts(data);
        onSelectRef.current({
          latitude: lat.toFixed(6),
          longitude: lng.toFixed(6),
          location,
          pincode,
        });
        setReverseStatus(location ? t("enterprise.locationPicker.selectedAddress", { address: location }) : null);
      } catch {
        if (!signal.aborted) {
          setReverseStatus(null);
        }
      }
    };

    let reverseAbort: AbortController | null = null;

    const placeOrMoveMarker = (lat: number, lng: number, shouldReverse: boolean) => {
      const L = leafletRef.current;
      const map = mapInstanceRef.current;
      if (!L || !map) return;

      if (!markerRef.current) {
        const m = L.marker([lat, lng], { draggable: true }).addTo(map);
        m.on("dragend", () => {
          const pos = m.getLatLng();
          onSelectRef.current({
            latitude: pos.lat.toFixed(6),
            longitude: pos.lng.toFixed(6),
          });
          reverseAbort?.abort();
          reverseAbort = new AbortController();
          void reverseGeocode(pos.lat, pos.lng, reverseAbort.signal);
        });
        markerRef.current = m;
      } else {
        markerRef.current.setLatLng([lat, lng]);
      }

      if (shouldReverse) {
        onSelectRef.current({
          latitude: lat.toFixed(6),
          longitude: lng.toFixed(6),
        });
        reverseAbort?.abort();
        reverseAbort = new AbortController();
        void reverseGeocode(lat, lng, reverseAbort.signal);
      }
    };

    void ensureLeafletLoaded()
      .then((L) => {
        if (cancelled || !container) return;
        leafletRef.current = L;
        container.replaceChildren();
        const initialCenter: [number, number] = hasValidCoords ? [parsedLat, parsedLng] : DEFAULT_CENTER;
        const map = L.map(container, { scrollWheelZoom: false }).setView(initialCenter, hasValidCoords ? 13 : 5);
        L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
          maxZoom: 19,
          attribution: "&copy; OpenStreetMap contributors",
        }).addTo(map);
        mapInstanceRef.current = map;

        if (hasValidCoords) {
          placeOrMoveMarker(parsedLat, parsedLng, false);
        }

        map.on("click", (e) => {
          placeOrMoveMarker(e.latlng.lat, e.latlng.lng, true);
        });

        setTimeout(() => map.invalidateSize(), 150);
      })
      .catch((err: unknown) => {
        if (!cancelled) {
          setMapError(err instanceof Error ? err.message : t("enterprise.locationPicker.mapLoadError"));
        }
      });

    return () => {
      cancelled = true;
      reverseAbort?.abort();
      markerRef.current = null;
      mapInstanceRef.current?.remove();
      mapInstanceRef.current = null;
    };
    // Initialize map once per modal mount; external coordinate edits sync in separate effect
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (!hasValidCoords || !mapInstanceRef.current || !leafletRef.current) return;
    const pos: [number, number] = [parsedLat, parsedLng];
    if (!markerRef.current) {
      const m = leafletRef.current.marker(pos, { draggable: true }).addTo(mapInstanceRef.current);
      markerRef.current = m;
    } else {
      markerRef.current.setLatLng(pos);
    }
    mapInstanceRef.current.setView(pos, 13);
  }, [hasValidCoords, parsedLat, parsedLng]);

  useEffect(() => {
    const trimmed = query.trim();
    if (trimmed.length < 3) {
      return;
    }

    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      setSearching(true);
      setSearchError(null);
      try {
        const url = `https://nominatim.openstreetmap.org/search?format=jsonv2&addressdetails=1&limit=5&q=${encodeURIComponent(trimmed)}`;
        const response = await fetch(url, {
          headers: { Accept: "application/json" },
          signal: controller.signal,
        });
        if (!response.ok) {
          throw new Error(t("enterprise.locationPicker.searchFailed"));
        }
        const data = (await response.json()) as NominatimResult[];
        if (controller.signal.aborted) return;
        setResults(Array.isArray(data) ? data : []);
        setHasSearched(true);
      } catch (err: unknown) {
        if (controller.signal.aborted) return;
        setSearchError(err instanceof Error ? err.message : t("enterprise.locationPicker.searchFailed"));
        setResults([]);
      } finally {
        if (!controller.signal.aborted) setSearching(false);
      }
    }, 450);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [query, t]);

  const handleQueryChange = (nextQuery: string) => {
    setQuery(nextQuery);
    if (nextQuery.trim().length < 3) {
      setResults([]);
      setSearchError(null);
      setHasSearched(false);
      setSearching(false);
    }
  };

  const handleChooseResult = (item: NominatimResult) => {
    const lat = Number(item.lat);
    const lng = Number(item.lon);
    if (!Number.isFinite(lat) || !Number.isFinite(lng)) return;
    const { location, pincode } = extractLocationParts(item);
    onSelectLocation({
      latitude: lat.toFixed(6),
      longitude: lng.toFixed(6),
      location,
      pincode,
    });
    setResults([]);
    setHasSearched(false);
    setQuery(item.display_name);
    setReverseStatus(location ? t("enterprise.locationPicker.selectedAddress", { address: location }) : null);
    if (mapInstanceRef.current && leafletRef.current) {
      if (!markerRef.current) {
        markerRef.current = leafletRef.current.marker([lat, lng], { draggable: true }).addTo(mapInstanceRef.current);
      } else {
        markerRef.current.setLatLng([lat, lng]);
      }
      mapInstanceRef.current.setView([lat, lng], 14);
    }
  };

  return (
    <div className="space-y-2 rounded-xl border border-border bg-muted/20 p-3">
      <div className="space-y-1.5">
        <Label htmlFor="zone-location-search">{t("enterprise.locationPicker.searchLabel")}</Label>
        <div className="relative">
          <Search className="pointer-events-none absolute left-2.5 top-2.5 size-4 text-muted-foreground" aria-hidden="true" />
          <Input
            id="zone-location-search"
            type="search"
            className="pl-8 pr-8"
            placeholder={t("enterprise.locationPicker.searchPlaceholder")}
            value={query}
            onChange={(e) => handleQueryChange(e.target.value)}
          />
          {searching && (
            <Loader2 className="absolute right-2.5 top-2.5 size-4 animate-spin text-muted-foreground" aria-hidden="true" />
          )}
        </div>
        <p className="text-[11px] text-muted-foreground">{t("enterprise.locationPicker.helpText")}</p>
      </div>

      {searchError && (
        <p role="alert" className="text-xs text-destructive">{searchError}</p>
      )}

      {!searching && !searchError && hasSearched && results.length === 0 && (
        <p className="text-xs text-muted-foreground">{t("enterprise.locationPicker.noResults")}</p>
      )}

      {results.length > 0 && (
        <ul className="max-h-40 divide-y divide-border overflow-y-auto rounded-lg border border-border bg-card text-xs" role="listbox" aria-label={t("enterprise.locationPicker.resultsAria")}>
          {results.map((item) => (
            <li key={item.place_id}>
              <button
                type="button"
                className="flex w-full items-start gap-2 px-3 py-2 text-left hover:bg-muted/60 focus:bg-muted/60 focus:outline-none"
                onClick={() => handleChooseResult(item)}
              >
                <MapPin className="mt-0.5 size-3.5 shrink-0 text-primary" aria-hidden="true" />
                <span className="line-clamp-2 text-foreground">{item.display_name}</span>
              </button>
            </li>
          ))}
        </ul>
      )}

      {mapError ? (
        <div role="alert" className="rounded-lg border border-destructive/25 bg-destructive-soft p-3 text-xs text-destructive">
          {mapError}
        </div>
      ) : (
        <div
          ref={mapContainerRef}
          className="h-[210px] w-full overflow-hidden rounded-lg border border-border bg-muted"
          aria-label={t("enterprise.locationPicker.mapAria")}
        />
      )}

      {reverseStatus && (
        <p className="text-[11px] text-muted-foreground" aria-live="polite">{reverseStatus}</p>
      )}
    </div>
  );
}
