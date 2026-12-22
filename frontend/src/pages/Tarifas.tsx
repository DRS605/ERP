import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista, useIr } from "../lib/ruta";
import { sinAplicar, vigencia, type Tarifa } from "../lib/tarifas";
import { FichaTarifa } from "./FichaTarifa";

/** Tarifas de venta: cuál se aplica por defecto, cuándo vale cada una, en qué divisa y cuántos clientes la tienen. */
export function Tarifas() {
  const toast = useToast();
  const ir = useIr();
  const [tarifas, setTarifas] = useState<Tarifa[] | null>(null);
  const [clientes, setClientes] = useState<Record<string, number>>({});
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Tarifa[]>("/tarifas").then((l) => { setTarifas(l ?? []); setError(""); }).catch((e: Error) => setError(e.message));
    api.get<Record<string, number>>("/tarifas/clientes").then((c) => setClientes(c ?? {})).catch(() => setClientes({}));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(tarifas, {
    cargar: (id) => api.get<Tarifa>(`/tarifas/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return (tarifas ?? []).filter((t) => (verInactivas || t.activa) && (!q || [t.codigo, t.nombre, t.descripcion].some((v) => (v ?? "").toLowerCase().includes(q))));
  }, [tarifas, verInactivas, busqueda]);
  const inactivas = (tarifas ?? []).filter((t) => !t.activa).length;

  const columnas: Columna<Tarifa>[] = [
    { clave: "codigo", titulo: "Código", valor: (t) => t.codigo ?? "", render: (t) => <span className="mono">{t.codigo}</span> },
    {
      clave: "nombre", titulo: "Tarifa", valor: (t) => t.nombre,
      render: (t) => {
        const motivo = sinAplicar(t);
        return (
          <>
            <strong>{t.nombre}</strong>
            {t.esDefecto && <span className="pill ok marca-baja">Por defecto</span>}
            {motivo && <span className={`pill marca-baja ${t.activa ? "warn" : "err"}`}>{motivo}</span>}
          </>
        );
      },
    },
    { clave: "vigencia", titulo: "Cuándo vale", filtro: false, valor: (t) => t.fechaInicio ?? "", render: (t) => vigencia(t) || "Siempre" },
    { clave: "divisa", titulo: "Divisa", filtro: "opciones", valor: (t) => t.divisa, render: (t) => t.divisa },
    { clave: "iva", titulo: "Precios", filtro: "opciones", valor: (t) => (t.preciosConIva ? "Con IVA" : "Sin IVA"), render: (t) => (t.preciosConIva ? "Con IVA" : "Sin IVA") },
    { clave: "empresa", titulo: "La usan", filtro: "opciones", valor: (t) => (t.empresaId ? "Solo esta empresa" : "Todo el grupo"), render: (t) => (t.empresaId ? "Solo esta empresa" : "Todo el grupo") },
    { clave: "articulos", titulo: "Artículos", numerica: true, valor: (t) => t.articulos, render: (t) => t.articulos || "—" },
    { clave: "familias", titulo: "Familias", numerica: true, valor: (t) => t.familias, render: (t) => t.familias || "—" },
    { clave: "clientes", titulo: "Clientes", numerica: true, valor: (t) => clientes[t.id] ?? 0, render: (t) => clientes[t.id] ?? "—" },
  ];
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/tarifas" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaTarifa
            key={ficha.apertura}
            tarifa={ficha.registro}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCreada={(t, mensaje) => {
              toast(mensaje, "ok");
              cargar();
              abrir(t, new URLSearchParams("pestana=precios"));
            }}
            onCambio={cargar}
            onAbrirArticulo={ir && ((id) => ir(`/productos/${id}`))}
            onAbrirCliente={ir && ((id) => ir(`/clientes/${id}`))}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Tarifas de venta</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar tarifas" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(inactivas > 0 || verInactivas) && (
                <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas} onClick={() => setVerInactivas((v) => !v)}>
                  {verInactivas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{inactivas}</span>
                </button>
              )}
              {sesion.tienePermiso("producto.gestionar") && <button className="btn small" onClick={() => abrir(null)}>+ Nueva tarifa</button>}
            </div>
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {tarifas === null && !error && <p className="muted">Cargando…</p>}

          {tarifas && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["tarifa", "tarifas"]} exportarComo="tarifas" claveFila={(t) => t.id} onFila={(t) => abrir(t)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : "No hay tarifas: todo se vende al precio de la ficha de cada artículo."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
