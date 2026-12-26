import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { DocumentosEnlazados } from "../components/Enlace";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { api } from "../lib/cliente";
import {
  COMPENSACIONES, ESTADOS_DEVOLUCION_COMPRA, ESTADOS_FILTRO_DEVOLUCION, filtrosDeDevoluciones, filtrosDevolucionesApi, nombreCausa, type FiltrosDevolucionesCompra, type ListaDevolucionesCompra, type ResumenDevolucionCompra,
} from "../lib/devolucionesCompra";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { redondear } from "../lib/redondeo";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaDevolucionCompra } from "./FichaDevolucionCompra";
import { NuevaDevolucionCompra } from "./NuevaDevolucionCompra";

/** Las devoluciones a proveedor: qué mercancía se ha devuelto, a quién y qué falta por abonar o reponer. Cada una se abre a página completa (/devoluciones-compra/{id}). */
export function DevolucionesCompra() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaDevolucionesCompra | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosDevolucionesCompra>(() => filtrosDeDevoluciones(inicial));
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const puede = sesion.tienePermiso("compra.gestionar");

  const consulta = consultaDe(filtrosDevolucionesApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaDevolucionesCompra>(`/compras/devoluciones${consulta}`)
      .then((l) => { if (vigente) { setLista({ devoluciones: l?.devoluciones ?? [], hayMas: !!l?.hayMas }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const devoluciones = useMemo(() => lista?.devoluciones ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && devoluciones, {
    // La ficha la lee entera, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosDevolucionesCompra>) => {
    setFiltros((f) => ({ ...f, ...cambio }));
    setElegidas(new Set());
  };
  const columnas = useMemo<Columna<ResumenDevolucionCompra>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
    return [
      {
        clave: "marca", titulo: "", cabecera: (visibles) => <MarcaFilas claves={visibles.map((d) => d.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todas" />,
        render: (d) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[d.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${d.numeroCompleto}`} /></span>,
      },
      { clave: "fecha", titulo: "Fecha", valor: (d) => d.fecha, render: (d) => fecha(d.fecha) },
      { clave: "numero", titulo: "Número", valor: (d) => d.numeroCompleto, render: (d) => <><strong className="mono entero">{d.numeroCompleto}</strong>{d.autorizacion && <span className="dato-menor mono" title="Nº de autorización">{d.autorizacion}</span>}</> },
      { clave: "proveedor", titulo: "Proveedor", minimo: 200, valor: (d) => d.proveedorTexto, render: (d) => <>{d.proveedorTexto}<span className="dato-menor dos-lineas" title={d.articulos}>{d.articulos}</span></> },
      { clave: "articulos", titulo: "Artículos", soloExportar: true, valor: (d) => d.articulos, render: () => null },
      { clave: "causa", titulo: "Causa", minimo: 150, filtro: "opciones", valor: (d) => nombreCausa(d.causa), render: (d) => nombreCausa(d.causa) },
      { clave: "autorizacion", titulo: "Nº de autorización", soloExportar: true, valor: (d) => d.autorizacion ?? "", render: () => null },
      { clave: "referencia", titulo: "Referencia del proveedor", soloExportar: true, valor: (d) => d.referencia ?? "", render: () => null },
      {
        clave: "albaranes", titulo: "Albaranes", valor: (d) => d.albaranes.map((a) => a.numeroCompleto).join(", "),
        render: (d) => <span onClick={(e) => e.stopPropagation()}><DocumentosEnlazados documentos={d.albaranes.map((a) => ({ id: a.id, numero: a.numeroCompleto }))} base="/albaranes-compra" /></span>,
      },
      { clave: "salida", titulo: "Salida", soloExportar: true, valor: (d) => d.fechaSalida ?? "", render: () => null },
      { clave: "compensacion", titulo: "Compensación", soloExportar: true, valor: (d) => COMPENSACIONES.find((c) => c.valor === d.compensacion)?.nombre ?? "", render: () => null },
      { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (d) => ESTADOS_DEVOLUCION_COMPRA[d.estado].nombre, render: (d) => <span className={`pill ${ESTADOS_DEVOLUCION_COMPRA[d.estado].clase}`}>{ESTADOS_DEVOLUCION_COMPRA[d.estado].nombre}</span> },
      { clave: "abonos", titulo: "Abonos", soloExportar: true, valor: (d) => d.abonos.map((a) => a.numeroCompleto).join(", "), render: () => null },
      // Lo anulado no suma.
      { clave: "total", titulo: "Importe", numerica: true, valor: (d) => (d.estado === "Anulada" ? 0 : d.total), suma: (t) => eur(t), render: (d) => (d.estado === "Anulada" ? <s className="muted">{eur(d.total)}</s> : <>{eur(d.total)}<EnSuMoneda divisa={d.divisa} importe={d.totalDivisa} /></>) },
      { clave: "porCompensar", titulo: "Por compensar", numerica: true, valor: (d) => d.porCompensar, suma: (t) => eur(t), render: (d) => (d.porCompensar !== 0 ? <strong>{eur(d.porCompensar)}</strong> : "") },
    ];
  }, [elegidas]);
  const tabla = useTabla(columnas, devoluciones);
  const marcadas = devoluciones.filter((d) => elegidas.has(d.id));
  // Una rectificativa es de un solo proveedor y va en una sola moneda.
  const abonables = sesion.tienePermiso("gasto.gestionar") && marcadas.length > 0 && marcadas.every((d) => d.estado === "PorAbonar" && d.proveedorId === marcadas[0].proveedorId && (d.proveedorId || d.proveedorTexto === marcadas[0].proveedorTexto) && d.divisa === marcadas[0].divisa);

  return (
    <>
      <RutaFicha base="/devoluciones-compra" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaDevolucionCompra key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaDevolucionCompra key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecha={(d) => { toast(`Devolución ${d.numeroCompleto} registrada.`, "ok"); cargar(); abrir({ id: d.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Devoluciones a proveedores</h1>
            <div className="acciones-lista">{puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva devolución</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar devoluciones" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value })}>
              <option value="">Todos los estados</option>
              {ESTADOS_FILTRO_DEVOLUCION.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {marcadas.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con las devoluciones seleccionadas">
              <strong>{marcadas.length} {marcadas.length === 1 ? "seleccionada" : "seleccionadas"} · {eur(redondear(marcadas.reduce((t, d) => t + (d.estado === "Anulada" ? 0 : d.total), 0), 2))}</strong>
              <DocumentosJuntos clase="devolucionCompra" documentos={marcadas.map((d) => ({ id: d.id, numeroCompleto: d.numeroCompleto, clienteNombre: d.proveedorTexto }))} />
              {ir && abonables && <button type="button" className="btn small secondary" onClick={() => ir(`/facturas-compra/nuevo?devoluciones=${marcadas.map((d) => d.id).join(",")}`)}>{marcadas.length === 1 ? "Registrar abono" : "Registrar abono conjunto"}</button>}
              <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["devolución", "devoluciones"]} exportarComo="devoluciones-compra" claveFila={(d) => d.id} onFila={(d) => abrir(d)} vacio={Object.values(filtros).some(Boolean) ? "Sin resultados." : "No hay devoluciones a proveedores."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
