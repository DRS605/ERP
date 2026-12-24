import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { useMotivosIncidencia } from "../lib/devolucionesVenta";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import {
  DOCUMENTOS_COMPENSACION, ESTADOS_RECLAMACION, filtrosDeConsulta, nombreCanal, sinContestar, useOpcionesReclamacion, type FiltrosReclamaciones, type ListaReclamaciones, type ResumenReclamacion,
} from "../lib/reclamacionesVenta";
import { RutaFicha, useConsulta, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaReclamacionVenta } from "./FichaReclamacionVenta";
import { NuevaReclamacionVenta } from "./NuevaReclamacionVenta";

/** Lo que reclaman los clientes: a quién hay que contestar y para cuándo, y qué falta por compensar. Cada reclamación se abre a página completa (/reclamaciones/{id}). */
export function ReclamacionesVenta() {
  const toast = useToast();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaReclamaciones | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosReclamaciones>(() => filtrosDeConsulta(inicial));
  const [motivos] = useMotivosIncidencia();
  const opciones = useOpcionesReclamacion();
  const puede = sesion.tienePermiso("factura.emitir");

  const consulta = consultaDe({ ...filtros, pendientes: filtros.pendientes ? "true" : "", vencidas: filtros.vencidas ? "true" : "" });
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaReclamaciones>(`/reclamaciones-venta${consulta}`)
      .then((l) => { if (vigente) { setLista({ reclamaciones: l?.reclamaciones ?? [], hayMas: !!l?.hayMas }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const reclamaciones = useMemo(() => lista?.reclamaciones ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && reclamaciones, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const poner = (cambio: Partial<FiltrosReclamaciones>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/reclamaciones-venta/lista.${formato}${consulta}`, `reclamaciones-venta.${formato}`).catch((e: Error) => toast(e.message, "err"));

  const columnas = useMemo<Columna<ResumenReclamacion>[]>(() => [
    { clave: "fecha", titulo: "Fecha", valor: (r) => r.fecha, render: (r) => fecha(r.fecha) },
    { clave: "numero", titulo: "Número", valor: (r) => r.numeroCompleto, render: (r) => <><strong className="mono entero">{r.numeroCompleto}</strong>{r.referencia && <span className="dato-menor">{r.referencia}</span>}</> },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (r) => r.clienteNombre, render: (r) => <>{r.clienteNombre}{r.facturarANombre && <span className="dato-menor">Se factura a {r.facturarANombre}</span>}</> },
    { clave: "motivo", titulo: "Motivo", minimo: 190, filtro: "opciones", valor: (r) => r.motivoNombre, render: (r) => <span title={r.descripcion}>{r.motivoNombre}<span className="dato-menor dos-lineas">{r.articulos || r.descripcion}</span></span> },
    { clave: "articulos", titulo: "Artículos", soloExportar: true, valor: (r) => r.articulos, render: () => null },
    { clave: "descripcion", titulo: "Lo que cuenta", soloExportar: true, valor: (r) => r.descripcion, render: () => null },
    {
      clave: "de", titulo: "Salió con", valor: (r) => [...r.albaranes, ...r.facturas].map((x) => x.numero).join(", "),
      render: (r) => <><DocumentosEnlazados documentos={r.albaranes} base="/albaranes" />{r.albaranes.length > 0 && r.facturas.length > 0 && ", "}<DocumentosEnlazados documentos={r.facturas} base="/facturas" /></>,
    },
    { clave: "canal", titulo: "Cómo llegó", soloExportar: true, valor: (r) => nombreCanal(r.canal), render: () => null },
    { clave: "responsable", titulo: "La lleva", soloExportar: true, valor: (r) => r.responsableNombre ?? "", render: () => null },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => ESTADOS_RECLAMACION[r.estado].nombre, render: (r) => (
      <>
        <span className={`pill ${ESTADOS_RECLAMACION[r.estado].clase}`}>{ESTADOS_RECLAMACION[r.estado].nombre}</span>
        {r.responsableNombre && <span className="dato-menor">La lleva {r.responsableNombre}</span>}
        {sinContestar(r) && r.contestarAntesDe && <span className={`dato-menor ${r.vencida ? "mal" : ""}`}>{r.vencida ? "Fuera de plazo desde el" : "Contestar antes del"} {fecha(r.contestarAntesDe)}</span>}
      </>
    ) },
    { clave: "plazo", titulo: "Contestar antes del", soloExportar: true, valor: (r) => (sinContestar(r) ? r.contestarAntesDe ?? "" : ""), render: () => null },
    { clave: "contestada", titulo: "Contestada el", soloExportar: true, valor: (r) => r.fechaResolucion ?? "", render: () => null },
    { clave: "compensada", titulo: "Compensada con", soloExportar: true, valor: (r) => r.compensaciones.map((c) => c.numero).join(", "), render: () => null },
    // Lo anulado no suma.
    { clave: "reclamado", titulo: "Reclama", numerica: true, valor: (r) => (r.estado === "Anulada" ? 0 : r.reclamado), suma: (t) => eur(t), render: (r) => (r.estado === "Anulada" ? <s className="muted">{eur(r.reclamado)}</s> : r.reclamado ? eur(r.reclamado) : "") },
    { clave: "reconocido", titulo: "Se le reconoce", numerica: true, valor: (r) => r.reconocido, suma: (t) => eur(t), render: (r) => (
      <>
        {r.reconocido ? eur(r.reconocido) : ""}
        {r.compensaciones.length > 0 && (
          <span className="dato-menor">{r.compensaciones.map((c, i) => <span key={`${c.documento}${c.id}`}>{i > 0 && ", "}<Enlace a={`${DOCUMENTOS_COMPENSACION[c.documento].ruta}/${c.id}`} className="mono entero">{c.numero}</Enlace></span>)}</span>
        )}
      </>
    ) },
    { clave: "pendiente", titulo: "Por compensar", numerica: true, valor: (r) => r.porCompensar, suma: (t) => eur(t), render: (r) => (r.porCompensar ? <strong>{eur(r.porCompensar)}</strong> : "") },
  ], []);
  const tabla = useTabla(columnas, reclamaciones);

  return (
    <>
      <RutaFicha base="/reclamaciones" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaReclamacionVenta key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaReclamacionVenta key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecha={(r) => { toast(`Reclamación ${r.numeroCompleto} apuntada.`, "ok"); cargar(); abrir({ id: r.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Reclamaciones de clientes</h1>
            <div className="acciones-lista">
              <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>
              {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva reclamación</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar reclamaciones" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value as FiltrosReclamaciones["estado"] })}>
              <option value="">Todos los estados</option>
              {Object.entries(ESTADOS_RECLAMACION).map(([valor, x]) => <option key={valor} value={valor}>{x.nombre}</option>)}
            </select>
            <select aria-label="Motivo" value={filtros.motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
              <option value="">Todos los motivos</option>
              {motivos.filter((m) => m.paraReclamaciones).map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
            </select>
            {(opciones?.responsables.length ?? 0) > 1 && (
              <select aria-label="Quién la lleva" value={filtros.responsableId} onChange={(e) => poner({ responsableId: e.target.value })}>
                <option value="">La lleve quien la lleve</option>
                {opciones?.responsables.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            <label className="casilla"><input type="checkbox" checked={filtros.pendientes} onChange={(e) => poner({ pendientes: e.target.checked })} /> Con algo por hacer</label>
            <label className="casilla"><input type="checkbox" checked={filtros.vencidas} onChange={(e) => poner({ vencidas: e.target.checked })} /> Fuera de plazo</label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más reclamaciones de las que caben. Acorta las fechas o busca algo concreto para verlas.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["reclamación", "reclamaciones"]} exportarComo="reclamaciones-venta" claveFila={(r) => r.id} onFila={(r) => abrir(r)}
                vacio={Object.values(filtros).some(Boolean) ? "Ninguna coincide con la búsqueda." : "Aún no ha reclamado ningún cliente."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
