import { useEffect, useMemo, useRef, useState } from "react";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { Link } from "react-router-dom";
import { ArrowLeft, MapPin } from "lucide-react";

import { Button, StatusBadge } from "../../../shared/components";
import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import { formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";

export interface EnterpriseMapZone {
  zoneId: number;
  zoneName: string;
  location: string | null;
  status: string;
  latitude: number | null;
  longitude: number | null;
  userCount: number;
  customerCount: number;
  meterCount: number;
  activeMeterCount: number;
  currentMonthConsumptionKwh: number;
  criticalAlertCount: number;
  hasConsumptionData: boolean;
}

interface ZoneMeterItem {
  meterId: number;
  meterNumber: string;
  ownerName: string;
  address: string | null;
  status: string;
  tariffCategory: string | null;
  lastReading: number | null;
  latitude: number | null;
  longitude: number | null;
}

interface GoogleMapBounds {
  extend(position: { lat: number; lng: number }): void;
}

interface GoogleMapInstance {
  fitBounds(bounds: GoogleMapBounds): void;
  setCenter(center: { lat: number; lng: number }): void;
  setZoom(zoom: number): void;
}

interface GoogleMapMarker {
  setMap(map: GoogleMapInstance | null): void;
  addListener(eventName: string, handler: () => void): void;
}

interface GoogleMapInfoWindow {
  setContent(content: HTMLElement): void;
  open(options: { map: GoogleMapInstance; anchor: GoogleMapMarker }): void;
}

interface GoogleMapsApi {
  Map: new (element: HTMLElement, options: Record<string, unknown>) => GoogleMapInstance;
  Marker: new (options: Record<string, unknown>) => GoogleMapMarker;
  InfoWindow: new () => GoogleMapInfoWindow;
  LatLngBounds: new () => GoogleMapBounds;
}

type LeafletPosition = [number, number];

interface LeafletLayerGroup {
  addTo(map: LeafletMapInstance): LeafletLayerGroup;
  clearLayers(): void;
}

interface LeafletMapInstance {
  setView(center: LeafletPosition, zoom: number): LeafletMapInstance;
  fitBounds(bounds: LeafletPosition[], options?: Record<string, unknown>): void;
  remove(): void;
}

interface LeafletMarker {
  addTo(target: LeafletMapInstance | LeafletLayerGroup): LeafletMarker;
  bindPopup(content: HTMLElement): LeafletMarker;
  on(eventName: string, handler: () => void): void;
  openPopup(): void;
}

interface LeafletLayer {
  addTo(map: LeafletMapInstance): LeafletLayer;
}

interface LeafletApi {
  map(element: HTMLElement, options: Record<string, unknown>): LeafletMapInstance;
  tileLayer(url: string, options: Record<string, unknown>): LeafletLayer;
  layerGroup(): LeafletLayerGroup;
  marker(position: LeafletPosition, options: Record<string, unknown>): LeafletMarker;
  divIcon(options: Record<string, unknown>): unknown;
}

declare global {
  interface Window {
    google?: { maps?: GoogleMapsApi };
    mdmsGoogleMapsLoader?: Promise<GoogleMapsApi>;
    L?: LeafletApi;
    mdmsLeafletLoader?: Promise<LeafletApi>;
  }
}

const GOOGLE_MAPS_SCRIPT_ID = "mdms-google-maps-script";
const LEAFLET_SCRIPT_ID = "mdms-leaflet-script";
const LEAFLET_STYLE_ID = "mdms-leaflet-style";

function getMeterStatusColor(status: string): string {
  switch (status.trim().toLowerCase()) {
    case "active":
      return "#16a34a";
    case "pending":
      return "#d97706";
    case "deactivated":
      return "#dc2626";
    default:
      return "#64748b";
  }
}

function isValidCoordinate(lat: number | null, lng: number | null): boolean {
  return (
    lat !== null &&
    lng !== null &&
    Number.isFinite(lat) &&
    Number.isFinite(lng) &&
    lat >= -90 &&
    lat <= 90 &&
    lng >= -180 &&
    lng <= 180
  );
}

function loadGoogleMaps(apiKey: string): Promise<GoogleMapsApi> {
  if (window.google?.maps) return Promise.resolve(window.google.maps);
  if (window.mdmsGoogleMapsLoader) return window.mdmsGoogleMapsLoader;

  const loader = new Promise<GoogleMapsApi>((resolve, reject) => {
    let script = document.getElementById(GOOGLE_MAPS_SCRIPT_ID) as HTMLScriptElement | null;
    const shouldAppend = !script;
    if (!script) {
      script = document.createElement("script");
      script.id = GOOGLE_MAPS_SCRIPT_ID;
      script.async = true;
      script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(apiKey)}&v=weekly`;
    }

    script.addEventListener("load", () => {
      if (window.google?.maps) resolve(window.google.maps);
      else reject(new Error("Google Maps loaded without its map library."));
    }, { once: true });
    script.addEventListener("error", () => {
      script?.remove();
      reject(new Error("Google Maps could not be loaded. Check the browser key and its Maps JavaScript API/referrer restrictions."));
    }, { once: true });
    if (shouldAppend) document.head.appendChild(script);
  });

  window.mdmsGoogleMapsLoader = loader.catch((error: unknown) => {
    window.mdmsGoogleMapsLoader = undefined;
    throw error;
  });
  return window.mdmsGoogleMapsLoader;
}

function loadLeaflet(): Promise<LeafletApi> {
  if (window.L) return Promise.resolve(window.L);
  if (window.mdmsLeafletLoader) return window.mdmsLeafletLoader;

  if (!document.getElementById(LEAFLET_STYLE_ID)) {
    const style = document.createElement("link");
    style.id = LEAFLET_STYLE_ID;
    style.rel = "stylesheet";
    style.href = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.css";
    document.head.appendChild(style);
  }

  const loader = new Promise<LeafletApi>((resolve, reject) => {
    let script = document.getElementById(LEAFLET_SCRIPT_ID) as HTMLScriptElement | null;
    const shouldAppend = !script;
    if (!script) {
      script = document.createElement("script");
      script.id = LEAFLET_SCRIPT_ID;
      script.async = true;
      script.src = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.js";
    }

    script.addEventListener("load", () => {
      if (window.L) resolve(window.L);
      else reject(new Error("OpenStreetMap could not initialize its map library."));
    }, { once: true });
    script.addEventListener("error", () => {
      script?.remove();
      reject(new Error("OpenStreetMap fallback could not be loaded. Check your internet connection."));
    }, { once: true });
    if (shouldAppend) document.head.appendChild(script);
  });

  window.mdmsLeafletLoader = loader.catch((error: unknown) => {
    window.mdmsLeafletLoader = undefined;
    throw error;
  });
  return window.mdmsLeafletLoader;
}

function makeZoneInfoContent(
  zone: EnterpriseMapZone,
  periodLabel: string | null,
  unit: string,
  t: TFunction,
  language: string,
) {
  const content = document.createElement("div");
  content.className = "min-w-48 space-y-1 text-sm";

  const heading = document.createElement("strong");
  heading.textContent = zone.zoneName;
  content.append(heading);

  const details = [
    t("enterprise.map.consumersSummary", {
      count: zone.customerCount,
    }),
    `${zone.hasConsumptionData ? formatLocalizedNumber(zone.currentMonthConsumptionKwh, { maximumFractionDigits: 2 }, language) : t("enterprise.map.noData")} ${unit} · ${periodLabel ?? t("enterprise.dashboard.currentMonth").toLowerCase()}`,
    t("enterprise.map.unresolvedCriticalAlerts", {
      count: zone.criticalAlertCount,
    }),
  ];
  for (const detail of details) {
    const line = document.createElement("div");
    line.textContent = detail;
    content.append(line);
  }
  if (zone.location) {
    const location = document.createElement("div");
    location.textContent = zone.location;
    content.append(location);
  }
  return content;
}

function makeMeterInfoContent(
  meter: ZoneMeterItem,
  unit: string,
  t: TFunction,
  language: string,
) {
  const content = document.createElement("div");
  content.className = "min-w-44 space-y-1 text-xs";

  const heading = document.createElement("strong");
  heading.textContent = `${meter.meterNumber} (${meter.status})`;
  content.append(heading);

  const lines = [
    meter.ownerName,
    meter.address || t("enterprise.map.noAddress"),
    [
      meter.tariffCategory,
      meter.lastReading != null
        ? `${formatLocalizedNumber(meter.lastReading, { maximumFractionDigits: 2 }, language)} ${unit}`
        : null,
    ]
      .filter(Boolean)
      .join(" · "),
  ].filter(Boolean);

  for (const text of lines) {
    const line = document.createElement("div");
    line.textContent = text;
    content.append(line);
  }
  return content;
}

interface EnterpriseZoneMapProps {
  zones: EnterpriseMapZone[];
  unit: string;
  periodLabel: string | null;
  loading?: boolean;
  error?: string | null;
}

export function EnterpriseZoneMap({ zones, unit, periodLabel, loading = false, error = null }: EnterpriseZoneMapProps) {
  const { t, i18n } = useTranslation();
  const mapElement = useRef<HTMLDivElement>(null);
  const showZonesRef = useRef<(() => void) | null>(null);
  const showMetersRef = useRef<((zone: EnterpriseMapZone, meters: ZoneMeterItem[]) => void) | null>(null);
  const [mapError, setMapError] = useState<string | null>(null);
  const [mapProvider, setMapProvider] = useState<string | null>(null);
  const [mapMessage, setMapMessage] = useState<string | null>(null);
  const [forceOpenStreetMap, setForceOpenStreetMap] = useState(false);
  const [selectedZone, setSelectedZone] = useState<EnterpriseMapZone | null>(null);
  const [zoneMeters, setZoneMeters] = useState<ZoneMeterItem[]>([]);
  const [metersLoading, setMetersLoading] = useState(false);
  const [metersError, setMetersError] = useState<string | null>(null);
  const apiKey = import.meta.env.VITE_GOOGLE_MAPS_API_KEY?.trim() ?? "";

  const visibleZones = useMemo(
    () => zones.filter((zone) => zone.zoneName.trim().toLocaleLowerCase() !== "a03 test zone"),
    [zones],
  );
  const locatedZones = useMemo(
    () => visibleZones.filter((zone) => isValidCoordinate(zone.latitude, zone.longitude)),
    [visibleZones],
  );
  const unlocatedZones = useMemo(() => visibleZones.filter((zone) => !locatedZones.includes(zone)), [visibleZones, locatedZones]);
  const locatedMeters = useMemo(
    () => zoneMeters.filter((meter) => isValidCoordinate(meter.latitude, meter.longitude)),
    [zoneMeters],
  );

  useEffect(() => {
    if (loading || error || !mapElement.current || locatedZones.length === 0) {
      setMapError(null);
      return;
    }

    let cancelled = false;
    let activeGoogleMarkers: GoogleMapMarker[] = [];
    let leafletMap: LeafletMapInstance | null = null;
    setMapError(null);
    setMapProvider(null);
    setMapMessage(null);

    const renderOpenStreetMap = async (reason: string) => {
      try {
        const leaflet = await loadLeaflet();
        if (cancelled || !mapElement.current) return;
        mapElement.current.replaceChildren();
        leafletMap = leaflet.map(mapElement.current, { scrollWheelZoom: false });
        leaflet.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
          maxZoom: 19,
          attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>',
        }).addTo(leafletMap);
        const markerLayer = leaflet.layerGroup().addTo(leafletMap);

        const renderLeafletZones = () => {
          if (!leafletMap) return;
          markerLayer.clearLayers();
          const bounds: LeafletPosition[] = [];
          locatedZones.forEach((zone) => {
            const position: LeafletPosition = [zone.latitude!, zone.longitude!];
            bounds.push(position);
            const marker = leaflet.marker(position, {
              title: zone.zoneName,
              icon: leaflet.divIcon({
                className: "enterprise-zone-map-marker-icon",
                html: '<span class="enterprise-map-marker"></span>',
                iconSize: [16, 16],
                iconAnchor: [8, 8],
              }),
            }).addTo(markerLayer);
            marker.bindPopup(makeZoneInfoContent(zone, periodLabel, unit, t, i18n.language));
            marker.on("mouseover", () => marker.openPopup());
            marker.on("click", () => {
              marker.openPopup();
              setSelectedZone(zone);
              setZoneMeters([]);
              setMetersError(null);
              setMetersLoading(true);
            });
          });
          if (bounds.length === 1) leafletMap.setView(bounds[0], 10);
          else leafletMap.fitBounds(bounds, { padding: [24, 24] });
        };

        const renderLeafletMeters = (zone: EnterpriseMapZone, meters: ZoneMeterItem[]) => {
          if (!leafletMap) return;
          markerLayer.clearLayers();
          if (meters.length === 0) {
            leafletMap.setView([zone.latitude!, zone.longitude!], 13);
            return;
          }
          const bounds: LeafletPosition[] = [];
          meters.forEach((meter) => {
            const position: LeafletPosition = [meter.latitude!, meter.longitude!];
            bounds.push(position);
            const color = getMeterStatusColor(meter.status);
            const marker = leaflet.marker(position, {
              title: `${meter.meterNumber} (${meter.status})`,
              icon: leaflet.divIcon({
                className: "enterprise-zone-map-marker-icon",
                html: `<span style="display:block;width:14px;height:14px;border-radius:999px;background:${color};border:2px solid #ffffff;box-shadow:0 1px 4px rgba(0,0,0,0.35);"></span>`,
                iconSize: [14, 14],
                iconAnchor: [7, 7],
              }),
            }).addTo(markerLayer);
            marker.bindPopup(makeMeterInfoContent(meter, unit, t, i18n.language));
            marker.on("mouseover", () => marker.openPopup());
            marker.on("click", () => marker.openPopup());
          });
          if (bounds.length === 1) leafletMap.setView(bounds[0], 14);
          else leafletMap.fitBounds(bounds, { padding: [28, 28] });
        };

        showZonesRef.current = renderLeafletZones;
        showMetersRef.current = renderLeafletMeters;
        renderLeafletZones();
        setMapProvider("OpenStreetMap");
        setMapMessage(`${reason} ${t("enterprise.map.osmAttribution")}`);
      } catch (fallbackError: unknown) {
        if (!cancelled) setMapError(fallbackError instanceof Error ? fallbackError.message : t("enterprise.map.loadError"));
      }
    };

    const initializeMap = async () => {
      if (!apiKey || forceOpenStreetMap) {
        const reason = forceOpenStreetMap
          ? t("enterprise.map.osmSelected")
          : t("enterprise.map.googleKeyMissing");
        await renderOpenStreetMap(reason);
        return;
      }

      try {
        const maps = await loadGoogleMaps(apiKey);
        if (cancelled || !mapElement.current) return;
        mapElement.current.replaceChildren();
        const firstZone = locatedZones[0];
        const map = new maps.Map(mapElement.current, {
          center: { lat: firstZone.latitude!, lng: firstZone.longitude! },
          zoom: 7,
          mapTypeControl: false,
          streetViewControl: false,
          clickableIcons: false,
          fullscreenControl: true,
        });
        const infoWindow = new maps.InfoWindow();

        const clearGoogleMarkers = () => {
          activeGoogleMarkers.forEach((m) => m.setMap(null));
          activeGoogleMarkers = [];
        };

        const renderGoogleZones = () => {
          clearGoogleMarkers();
          const bounds = new maps.LatLngBounds();
          activeGoogleMarkers = locatedZones.map((zone) => {
            const position = { lat: zone.latitude!, lng: zone.longitude! };
            bounds.extend(position);
            const marker = new maps.Marker({
              map,
              position,
              title: zone.zoneName,
              icon: { path: 0, fillColor: "#dc2626", fillOpacity: 1, strokeColor: "#ffffff", strokeWeight: 2, scale: 8 },
            });
            const openDetails = () => {
              infoWindow.setContent(makeZoneInfoContent(zone, periodLabel, unit, t, i18n.language));
              infoWindow.open({ map, anchor: marker });
            };
            marker.addListener("mouseover", openDetails);
            marker.addListener("click", () => {
              openDetails();
              setSelectedZone(zone);
              setZoneMeters([]);
              setMetersError(null);
              setMetersLoading(true);
            });
            return marker;
          });
          if (locatedZones.length === 1) map.setZoom(10);
          else map.fitBounds(bounds);
        };

        const renderGoogleMeters = (zone: EnterpriseMapZone, meters: ZoneMeterItem[]) => {
          clearGoogleMarkers();
          if (meters.length === 0) {
            map.setCenter({ lat: zone.latitude!, lng: zone.longitude! });
            map.setZoom(13);
            return;
          }
          const bounds = new maps.LatLngBounds();
          activeGoogleMarkers = meters.map((meter) => {
            const position = { lat: meter.latitude!, lng: meter.longitude! };
            bounds.extend(position);
            const marker = new maps.Marker({
              map,
              position,
              title: `${meter.meterNumber} (${meter.status})`,
              icon: {
                path: 0,
                fillColor: getMeterStatusColor(meter.status),
                fillOpacity: 1,
                strokeColor: "#ffffff",
                strokeWeight: 2,
                scale: 7,
              },
            });
            const openMeter = () => {
              infoWindow.setContent(makeMeterInfoContent(meter, unit, t, i18n.language));
              infoWindow.open({ map, anchor: marker });
            };
            marker.addListener("mouseover", openMeter);
            marker.addListener("click", openMeter);
            return marker;
          });
          if (meters.length === 1) {
            map.setCenter({ lat: meters[0].latitude!, lng: meters[0].longitude! });
            map.setZoom(14);
          } else {
            map.fitBounds(bounds);
          }
        };

        showZonesRef.current = renderGoogleZones;
        showMetersRef.current = renderGoogleMeters;
        renderGoogleZones();
        setMapProvider("Google Maps");
      } catch (loadError: unknown) {
        const reason = loadError instanceof Error ? loadError.message : t("enterprise.map.googleFailed");
        await renderOpenStreetMap(t("enterprise.map.googleUnavailableFallback", { reason }));
      }
    };

    void initializeMap();

    return () => {
      cancelled = true;
      showZonesRef.current = null;
      showMetersRef.current = null;
      activeGoogleMarkers.forEach((marker) => marker.setMap(null));
      leafletMap?.remove();
    };
  }, [apiKey, error, forceOpenStreetMap, loading, locatedZones, periodLabel, unit, t, i18n.language]);

  useEffect(() => {
    if (!selectedZone) {
      showZonesRef.current?.();
      return;
    }

    const controller = new AbortController();

    apiClient
      .get<PagedResult<ZoneMeterItem>>("/api/meters/paged", {
        params: {
          zoneId: selectedZone.zoneId,
          page: 1,
          pageSize: 100,
          sortBy: "meterNumber",
          sortDir: "asc",
        },
        signal: controller.signal,
      })
      .then((res) => {
        if (controller.signal.aborted) return;
        const items = res.data.items;
        setZoneMeters(items);
        const located = items.filter((m) => isValidCoordinate(m.latitude, m.longitude));
        showMetersRef.current?.(selectedZone, located);
      })
      .catch((err: unknown) => {
        if (controller.signal.aborted) return;
        setMetersError(err instanceof Error ? err.message : t("enterprise.map.drilldownLoadError"));
        setZoneMeters([]);
      })
      .finally(() => {
        if (!controller.signal.aborted) setMetersLoading(false);
      });

    return () => controller.abort();
  }, [selectedZone, t]);

  const handleBackToAllZones = () => {
    setSelectedZone(null);
    setZoneMeters([]);
    setMetersError(null);
    setMetersLoading(false);
    showZonesRef.current?.();
  };

  return (
    <section className="panel space-y-4 p-5" aria-labelledby="enterprise-zone-map-heading">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="eyebrow">{t("roles.enterprise.label")}</p>
          <h2 id="enterprise-zone-map-heading" className="text-base font-semibold text-foreground">{t("enterprise.map.title")}</h2>
          <p className="mt-1 text-sm text-muted-foreground">{t("enterprise.map.subtitle")}</p>
        </div>
        <div className="flex flex-wrap items-center gap-3">
          <span className="text-xs text-muted-foreground">
            {t("enterprise.map.mappedSummary", {
              mapped: formatLocalizedNumber(locatedZones.length, undefined, i18n.language),
              unmapped: formatLocalizedNumber(unlocatedZones.length, undefined, i18n.language),
            })}
          </span>
          {!loading && !error && locatedZones.length > 0 && (
            <button
              type="button"
              className="text-xs font-medium text-primary underline-offset-4 hover:underline"
              onClick={() => setForceOpenStreetMap((current) => !current)}
            >
              {forceOpenStreetMap ? t("enterprise.map.tryGoogleMaps") : t("enterprise.map.useOpenStreetMap")}
            </button>
          )}
        </div>
      </div>

      {error ? (
        <div role="alert" className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-sm text-destructive">{error}</div>
      ) : loading ? (
        <div className="h-[360px] animate-pulse rounded-xl bg-muted" aria-label={t("enterprise.map.loadingAria")} />
      ) : visibleZones.length === 0 ? (
        <div className="flex h-[300px] flex-col items-center justify-center gap-2 rounded-xl border border-dashed border-border text-center">
          <MapPin className="size-5 text-muted-foreground" aria-hidden="true" />
          <p className="text-sm font-medium text-foreground">{t("enterprise.map.noZones")}</p>
        </div>
      ) : locatedZones.length === 0 ? (
        <div role="status" className="rounded-xl border border-border bg-muted/40 p-4 text-sm text-muted-foreground">{t("enterprise.map.missingCoordinates")}</div>
      ) : mapError ? (
        <div role="alert" className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-sm text-destructive">{mapError}</div>
      ) : (
        <div ref={mapElement} className="h-[360px] overflow-hidden rounded-xl border border-border bg-muted" role="region" aria-label={t("enterprise.map.regionAria", { count: locatedZones.length })} />
      )}

      {selectedZone && (
        <div className="rounded-xl border border-border bg-muted/25 p-4 space-y-2.5" aria-live="polite">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="space-y-0.5">
              <div className="flex flex-wrap items-center gap-2">
                <h3 className="text-sm font-semibold text-foreground">
                  {t("enterprise.map.drilldownTitle", { zone: selectedZone.zoneName })}
                </h3>
                <StatusBadge status={selectedZone.status} />
              </div>
              <p className="text-xs text-muted-foreground">
                {t("enterprise.map.drilldownMetersSummary", {
                  active: formatLocalizedNumber(selectedZone.activeMeterCount, undefined, i18n.language),
                  total: formatLocalizedNumber(selectedZone.meterCount, undefined, i18n.language),
                })}
                {selectedZone.location ? ` · ${selectedZone.location}` : ""}
              </p>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <Button type="button" variant="outline" size="sm" onClick={handleBackToAllZones}>
                <ArrowLeft className="mr-1.5 size-3.5" aria-hidden="true" />
                {t("enterprise.map.backToAllZones")}
              </Button>
              <Button asChild variant="secondary" size="sm">
                <Link to={`/enterprise/zones/${selectedZone.zoneId}`}>
                  {t("enterprise.map.drilldownViewZone")}
                </Link>
              </Button>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-4 text-xs text-muted-foreground">
            <span className="inline-flex items-center gap-1.5">
              <span className="size-2.5 rounded-full" style={{ backgroundColor: "#16a34a" }} />
              {translateStatusLabel("Active", t)}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="size-2.5 rounded-full" style={{ backgroundColor: "#d97706" }} />
              {translateStatusLabel("Pending", t)}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="size-2.5 rounded-full" style={{ backgroundColor: "#dc2626" }} />
              {translateStatusLabel("Deactivated", t)}
            </span>
          </div>

          {metersLoading ? (
            <p className="text-xs text-muted-foreground">Loading meter markers...</p>
          ) : metersError ? (
            <div role="alert" className="rounded-lg border border-destructive/25 bg-destructive-soft p-3 text-xs text-destructive">
              {metersError}
            </div>
          ) : zoneMeters.length === 0 ? (
            <p className="text-xs text-muted-foreground">{t("enterprise.map.drilldownNoMeters")}</p>
          ) : locatedMeters.length === 0 ? (
            <p className="text-xs text-muted-foreground">
              0 of {zoneMeters.length} meters have coordinates. Edit meters in Zone Management to place markers on the map.
            </p>
          ) : locatedMeters.length < zoneMeters.length ? (
            <p className="text-xs text-muted-foreground">
              Showing {locatedMeters.length} of {zoneMeters.length} meters on the map ({zoneMeters.length - locatedMeters.length} missing coordinates).
            </p>
          ) : (
            <p className="text-xs text-muted-foreground">
              Showing {locatedMeters.length} meter {locatedMeters.length === 1 ? "marker" : "markers"} on the map.
            </p>
          )}
        </div>
      )}

      {mapMessage && !loading && !error && <p className="text-xs text-muted-foreground">{mapProvider}: {mapMessage}</p>}

      {unlocatedZones.length > 0 && !loading && !error && (
        <p className="text-xs text-muted-foreground">{t("enterprise.map.coordinatesUnavailableFor", { zones: unlocatedZones.map((zone) => zone.zoneName).join(", ") })}</p>
      )}
    </section>
  );
}
