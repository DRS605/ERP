import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { NuevoRecuento } from "../components/NuevoRecuento";
import { almacenDePartida, leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import type { Almacen } from "../lib/movimientosStock";
import { ESTADOS_RECUENTO, estadoRecuento, type EstadoRecuento, type Recuento } from "../lib/recuentos";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaRecuento } from "./FichaRecuento";

const SIN_FILTROS = { almacenId: "", estado: "" as "" | EstadoRecuento, desde: "", hasta: "" };

/** Los recuentos de inventario: cada uno se cuenta, se revisa y se regulariza a página completa (/recuentos/{id}). */
export function Recuentos() {
  const toast = useToast();
  const [lista, setLista] = useState<Recuento[] | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState(SIN_FILTROS);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const puede = sesion.tienePermiso("inventario.gestionar");
  const consulta = new URLSearchParams(Object.entries(filtros).filter(([, v]) => v)).toString();

  const cargar = useCallback(() => {
    let vigente = true;
    api.get<Recuento[]>(`/inventario/recuentos${consulta && `?${consulta}`}`)
      .then((l) => { if (vigente) { setLista(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [consulta]);
  useEffect(() => cargar(), [cargar]);
  useEffect(() => void leerAlmacenes().then(setAlmacenes), []);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const poner = (cambio: Partial<typeof SIN_FILTROS>) => setFiltros((f) => ({ ...f, ...cambio }));

  const varios = almacenes.length > 1;
  const columnas = useMemo<Columna<Recuento>[]>(() => [
    { clave: "fecha", titulo: "Fecha", valor: (r) => r.fecha, render: (r) => fecha(r.fecha) },
    { clave: "numero", titulo: "Número", render: (r) => <strong className="mono entero">{r.numero}</strong> },
    ...(varios ? [{ clave: "almacen", titulo: "Almacén", filtro: "opciones" as const, valor: (r: Recuento) => r.almacenNombre, render: (r: Recuento) => r.almacenNombre }] : []),
    { clave: "que", titulo: "Qué se cuenta", valor: (r) => [r.descripcion, r.alcance].filter(Boolean).join(" · "), render: (r) => <>{r.descripcion ?? r.alcance ?? "Todo el almacén"}{r.descripcion && <span className="dato-menor">{r.alcance ?? "Todo el almacén"}</span>}</> },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => estadoRecuento(r.estado).nombre, render: (r) => <><span className={`pill ${estadoRecuento(r.estado).clase}`}>{estadoRecuento(r.estado).nombre}</span>{r.regularizacionAnulada && <span className="dato-menor">Regularización anulada</span>}</> },
    { clave: "contadas", titulo: "Contado", numerica: true, valor: (r) => r.contadas, render: (r) => `${r.contadas} de ${r.lineas}` },
    { clave: "difieren", titulo: "No cuadran", numerica: true, valor: (r) => r.conDiferencia, render: (r) => (r.sinVerTeorico ? "" : r.conDiferencia) },
    // El dinero se escribe al regularizar; lo anulado no cambió nada.
    { clave: "falta", titulo: "Falta", numerica: true, valor: (r) => (r.estado === "Aplicado" && !r.regularizacionAnulada ? r.falta : 0), suma: (t) => eur(t), render: (r) => r.estado === "Aplicado" && r.falta > 0 && <span className="neg">{eur(r.falta)}</span> },
    { clave: "sobra", titulo: "Sobra", numerica: true, valor: (r) => (r.estado === "Aplicado" && !r.regularizacionAnulada ? r.sobra : 0), suma: (t) => eur(t), render: (r) => r.estado === "Aplicado" && r.sobra > 0 && eur(r.sobra) },
    { clave: "abrio", titulo: "Lo abrió", filtro: "opciones", render: (r) => r.creadoPorNombre },
  ], [varios]);
  const tabla = useTabla(columnas, lista ?? []);

  return (
    <>
      <RutaFicha base="/recuentos" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaRecuento key={ficha.registro.id} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Recuentos</h1>
            {puede && <div className="acciones-lista"><button type="button" className="btn small" onClick={() => abrir(null)} disabled={almacenes.length === 0}>+ Nuevo recuento</button></div>}
          </div>
          <div className="acciones-lista filtros-lista">
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value as "" | EstadoRecuento })}>
              <option value="">Todos los estados</option>
              {Object.entries(ESTADOS_RECUENTO).map(([valor, x]) => <option key={valor} value={valor}>{x.nombre}</option>)}
            </select>
            {varios && (
              <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
                <option value="">Todos los almacenes</option>
                {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["recuento", "recuentos"]} exportarComo="recuentos" claveFila={(r) => r.id} onFila={(r) => abrir(r)} vacio={consulta ? "Ninguno coincide con la búsqueda." : "No hay ningún recuento."} />
            </div>
          )}
          {ficha && almacenes.length > 0 && puede && (
            <NuevoRecuento almacenes={almacenes} almacenId={filtros.almacenId || almacenDePartida(almacenes)} onCerrar={cerrar} onAbierto={(r) => { toast(`Recuento ${r.numero} abierto.`, "ok"); cargar(); abrir(r); }} />
          )}
        </div>
      )}
    </>
  );
}
