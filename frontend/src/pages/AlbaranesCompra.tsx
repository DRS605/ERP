import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { DocumentosEnlazados } from "../components/Enlace";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { ESTADOS_ALBARAN_COMPRA, ESTADOS_FILTRO_ALBARAN_COMPRA, filtrosAlbaranesApi, filtrosDeAlbaranes, type FiltrosAlbaranesCompra, type ListaAlbaranesCompra, type ResumenAlbaranCompra } from "../lib/albaranesCompra";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import type { Almacen } from "../lib/movimientosStock";
import { redondear } from "../lib/redondeo";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaAlbaranCompra } from "./FichaAlbaranCompra";
import { NuevoAlbaranCompra } from "./NuevoAlbaranCompra";

/** Los albaranes de compra: qué mercancía ha entrado de cada proveedor y qué queda por facturar. Cada uno se abre a página completa (/albaranes-compra/{id}). */
export function AlbaranesCompra() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaAlbaranesCompra | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosAlbaranesCompra>(() => filtrosDeAlbaranes(inicial));
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const puede = sesion.tienePermiso("compra.gestionar");

  const consulta = consultaDe(filtrosAlbaranesApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaAlbaranesCompra>(`/compras/albaranes${consulta}`)
      .then((l) => { if (vigente) { setLista({ albaranes: l?.albaranes ?? [], hayMas: !!l?.hayMas }); setError(""); } })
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
  useEffect(() => void leerAlmacenes().then(setAlmacenes), []);

  const albaranes = useMemo(() => lista?.albaranes ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && albaranes, {
    // La ficha lee el albarán entero, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosAlbaranesCompra>) => {
    setFiltros((f) => ({ ...f, ...cambio }));
    setElegidos(new Set());
  };
  const columnas = useMemo<Columna<ResumenAlbaranCompra>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));
    return [
      {
        clave: "marca", titulo: "", cabecera: (visibles) => <MarcaFilas claves={visibles.map((a) => a.id)} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" />,
        render: (a) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[a.id]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${a.numeroCompleto}`} /></span>,
      },
      { clave: "fecha", titulo: "Fecha", valor: (a) => a.fecha, render: (a) => fecha(a.fecha) },
      { clave: "numero", titulo: "Número", valor: (a) => a.numeroCompleto, render: (a) => <strong className="mono entero">{a.numeroCompleto}</strong> },
      { clave: "proveedor", titulo: "Proveedor", minimo: 150, valor: (a) => a.proveedorNombre, render: (a) => a.proveedorNombre },
      { clave: "referencia", titulo: "Albarán del proveedor", valor: (a) => a.referencia ?? "", render: (a) => a.referencia && <span className="mono">{a.referencia}</span> },
      {
        clave: "pedidos", titulo: "Pedidos", valor: (a) => a.pedidos.map((p) => p.numeroCompleto).join(", "),
        render: (a) => <span onClick={(e) => e.stopPropagation()}><DocumentosEnlazados documentos={a.pedidos.map((p) => ({ id: p.id, numero: p.numeroCompleto }))} base="/pedidos-compra" /></span>,
      },
      {
        clave: "estado", titulo: "Estado", filtro: "opciones", valor: (a) => ESTADOS_ALBARAN_COMPRA[a.estado].nombre,
        render: (a) => <><span className={`pill ${ESTADOS_ALBARAN_COMPRA[a.estado].clase}`}>{ESTADOS_ALBARAN_COMPRA[a.estado].nombre}</span>{a.sinPrecio > 0 && a.sinPrecio < a.lineas && <span className="dato-menor">{a.sinPrecio} de {a.lineas} líneas</span>}</>,
      },
      { clave: "almacen", titulo: "Almacén", filtro: "opciones", soloExportar: almacenes.length < 2, valor: (a) => a.almacenNombre ?? "", render: (a) => a.almacenNombre && <span className="una-linea" title={a.almacenNombre}>{a.almacenNombre}</span> },
      { clave: "transportista", titulo: "Transportista", soloExportar: true, valor: (a) => a.transportistaNombre ?? "", render: () => null },
      { clave: "pago", titulo: "Forma de pago", soloExportar: true, valor: (a) => a.formaPagoNombre ?? "", render: () => null },
      // Lo anulado no suma.
      { clave: "base", titulo: "Base", numerica: true, valor: (a) => (a.estado === "Anulado" ? 0 : a.base), suma: (t) => eur(t), render: (a) => (a.estado === "Anulado" ? <s className="muted">{eur(a.base)}</s> : <>{eur(a.base)}<EnSuMoneda divisa={a.divisa} importe={a.baseDivisa} /></>) },
      { clave: "facturar", titulo: "Por facturar", numerica: true, valor: (a) => a.porFacturar, suma: (t) => eur(t), render: (a) => (a.porFacturar !== 0 ? <strong>{eur(a.porFacturar)}</strong> : "") },
    ];
  }, [elegidos, almacenes.length]);
  const tabla = useTabla(columnas, albaranes);
  const marcados = albaranes.filter((a) => elegidos.has(a.id));
  // Una factura es de un solo proveedor.
  const facturables = sesion.tienePermiso("gasto.gestionar") && marcados.length > 0 && marcados.every((a) => (a.porFacturar !== 0 || a.sinPrecio > 0) && a.estado !== "Anulado" && a.estado !== "SinFactura" && a.proveedorId === marcados[0].proveedorId && (a.proveedorId || a.proveedorNombre === marcados[0].proveedorNombre));

  return (
    <>
      <RutaFicha base="/albaranes-compra" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaAlbaranCompra key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevoAlbaranCompra key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecho={(a) => { toast(`Albarán ${a.numeroCompleto} registrado.`, "ok"); cargar(); abrir({ id: a.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Albaranes de compra</h1>
            <div className="acciones-lista">{puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo albarán</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar albaranes" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value })}>
              <option value="">Todos los estados</option>
              {ESTADOS_FILTRO_ALBARAN_COMPRA.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            {almacenes.length > 1 && (
              <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
                <option value="">Todos los almacenes</option>
                {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {marcados.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los albaranes seleccionados">
              <strong>{marcados.length} {marcados.length === 1 ? "seleccionado" : "seleccionados"} · {eur(redondear(marcados.reduce((t, a) => t + (a.estado === "Anulado" ? 0 : a.base), 0), 2))}</strong>
              <DocumentosJuntos clase="albaranCompra" sinEnviar documentos={marcados.map((a) => ({ id: a.id, numeroCompleto: a.numeroCompleto, clienteNombre: a.proveedorNombre }))} />
              {ir && facturables && <button type="button" className="btn small secondary" onClick={() => ir(`/facturas-compra/nuevo?albaranes=${marcados.map((a) => a.id).join(",")}`)}>{marcados.length === 1 ? "Facturar" : "Facturar en una factura"}</button>}
              <button type="button" className="btn small ghost" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["albarán", "albaranes"]} exportarComo="albaranes-compra" claveFila={(a) => a.id} onFila={(a) => abrir(a)} vacio={Object.values(filtros).some(Boolean) ? "Sin resultados." : "No hay albaranes de compra."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
