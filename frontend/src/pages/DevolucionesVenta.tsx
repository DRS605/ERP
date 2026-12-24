import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosEnlazados } from "../components/Enlace";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { ESTADOS_DEVOLUCION, filtrosDeConsulta, useMotivosIncidencia, type FiltrosDevoluciones, type ListaDevoluciones, type ResumenDevolucion } from "../lib/devolucionesVenta";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { RutaFicha, useConsulta, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaDevolucionVenta } from "./FichaDevolucionVenta";
import { NuevaDevolucionVenta } from "./NuevaDevolucionVenta";

/** Lo que devuelven los clientes: qué falta por llegar y qué falta por abonar. Cada devolución se abre a página completa (/devoluciones/{id}). */
export function DevolucionesVenta() {
  const toast = useToast();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaDevoluciones | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosDevoluciones>(() => filtrosDeConsulta(inicial));
  const [motivos] = useMotivosIncidencia();
  const puede = sesion.tienePermiso("factura.emitir");

  const consulta = consultaDe({ ...filtros });
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaDevoluciones>(`/devoluciones-venta${consulta}`)
      .then((l) => { if (vigente) { setLista({ devoluciones: l?.devoluciones ?? [], hayMas: !!l?.hayMas }); setError(""); } })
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

  const devoluciones = useMemo(() => lista?.devoluciones ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && devoluciones, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const poner = (cambio: Partial<FiltrosDevoluciones>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/devoluciones-venta/lista.${formato}${consulta}`, `devoluciones-venta.${formato}`).catch((e: Error) => toast(e.message, "err"));

  const columnas = useMemo<Columna<ResumenDevolucion>[]>(() => [
    { clave: "fecha", titulo: "Fecha", valor: (d) => d.fecha, render: (d) => fecha(d.fecha) },
    { clave: "numero", titulo: "Número", valor: (d) => d.numeroCompleto, render: (d) => <><strong className="mono entero">{d.numeroCompleto}</strong>{d.referencia && <span className="dato-menor">{d.referencia}</span>}</> },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (d) => d.clienteNombre, render: (d) => <>{d.clienteNombre}{d.facturarANombre && <span className="dato-menor">Se factura a {d.facturarANombre}</span>}</> },
    {
      clave: "de", titulo: "Salió con", valor: (d) => [...d.albaranes, ...d.facturas].map((x) => x.numero).join(", "),
      render: (d) => <><DocumentosEnlazados documentos={d.albaranes} base="/albaranes" />{d.albaranes.length > 0 && d.facturas.length > 0 && ", "}<DocumentosEnlazados documentos={d.facturas} base="/facturas" /></>,
    },
    { clave: "articulos", titulo: "Qué devuelve", minimo: 150, render: (d) => <span className="dos-lineas" title={d.articulos}>{d.articulos}</span>, valor: (d) => d.articulos },
    { clave: "motivo", titulo: "Motivo", minimo: 130, filtro: "opciones", render: (d) => d.motivoNombre, valor: (d) => d.motivoNombre },
    { clave: "recibida", titulo: "Llegó el", soloExportar: true, valor: (d) => d.fechaRecepcion ?? "", render: () => null },
    { clave: "almacen", titulo: "Almacén", soloExportar: true, valor: (d) => d.almacenNombre ?? "", render: () => null },
    { clave: "transportista", titulo: "Transportista", soloExportar: true, valor: (d) => d.transportistaNombre ?? "", render: () => null },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (d) => ESTADOS_DEVOLUCION[d.estado].nombre, render: (d) => <span className={`pill ${ESTADOS_DEVOLUCION[d.estado].clase}`}>{ESTADOS_DEVOLUCION[d.estado].nombre}</span> },
    { clave: "abonos", titulo: "Abonada con", valor: (d) => d.abonos.map((a) => a.numero).join(", "), render: (d) => <DocumentosEnlazados documentos={d.abonos} base="/facturas" /> },
    // Lo anulado no suma.
    { clave: "base", titulo: "Valía", numerica: true, valor: (d) => (d.estado === "Anulada" ? 0 : d.base), suma: (t) => eur(t), render: (d) => (d.estado === "Anulada" ? <s className="muted">{eur(d.base)}</s> : eur(d.base)) },
    { clave: "pendiente", titulo: "Por abonar", numerica: true, valor: (d) => d.basePorAbonar, suma: (t) => eur(t), render: (d) => (d.basePorAbonar !== 0 ? <strong>{eur(d.basePorAbonar)}</strong> : "") },
  ], []);
  const tabla = useTabla(columnas, devoluciones);

  return (
    <>
      <RutaFicha base="/devoluciones" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaDevolucionVenta key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaDevolucionVenta key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecha={(d) => { toast(`Devolución ${d.numeroCompleto} hecha.`, "ok"); cargar(); abrir({ id: d.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Devoluciones de clientes</h1>
            <div className="acciones-lista">
              <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>
              {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva devolución</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar devoluciones" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value as FiltrosDevoluciones["estado"] })}>
              <option value="">Todos los estados</option>
              {Object.entries(ESTADOS_DEVOLUCION).map(([valor, x]) => <option key={valor} value={valor}>{x.nombre}</option>)}
            </select>
            <select aria-label="Motivo" value={filtros.motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
              <option value="">Todos los motivos</option>
              {motivos.filter((m) => m.paraDevoluciones).map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más devoluciones de las que caben. Acorta las fechas o busca algo concreto para verlas.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["devolución", "devoluciones"]} exportarComo="devoluciones-venta" claveFila={(d) => d.id} onFila={(d) => abrir(d)}
                vacio={Object.values(filtros).some(Boolean) ? "Ninguna coincide con la búsqueda." : "Aún no ha devuelto nada ningún cliente."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
