import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { DocumentosEnlazados } from "../components/Enlace";
import { FacturarAlbaranes, facturasEmitidas } from "../components/FacturarAlbaranes";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { ESTADOS_ALBARAN, facturable, filtrosApi, filtrosDeConsulta, impedimentoFacturar, type FiltrosAlbaranes, type ListaAlbaranes, type ResumenAlbaran } from "../lib/albaranesVenta";
import { leerAlmacenes } from "../lib/almacenes";
import { rutaCartaDeAlbaranes } from "../lib/cartasPorte";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen } from "../lib/movimientosStock";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaAlbaranVenta } from "./FichaAlbaranVenta";
import { NuevoAlbaranVenta } from "./NuevoAlbaranVenta";

/** Los albaranes de venta: qué se ha entregado, qué falta por facturar y la factura de los que se elijan. Cada uno se abre a página completa (/albaranes/{id}). */
export function AlbaranesVenta() {
  const toast = useToast();
  const riesgo = useControlRiesgo();
  const inicial = useConsulta();
  const ir = useIr();
  const [lista, setLista] = useState<ListaAlbaranes | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosAlbaranes>(() => filtrosDeConsulta(inicial));
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [facturando, setFacturando] = useState<ResumenAlbaran[] | null>(null);
  const puede = sesion.tienePermiso("factura.emitir");

  const consulta = consultaDe(filtrosApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaAlbaranes>(`/albaranes-venta${consulta}`)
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

  const poner = (cambio: Partial<FiltrosAlbaranes>) => { setFiltros((f) => ({ ...f, ...cambio })); setElegidos(new Set()); };
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/albaranes-venta/lista.${formato}${consulta}`, `albaranes-venta.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const marcados = albaranes.filter((a) => elegidos.has(a.id));
  const porFacturar = marcados.filter((a) => facturable(a.estado) || a.estado === "PendienteValorar");
  const impedimento = porFacturar.length > 0 ? impedimentoFacturar(porFacturar) : null;

  const conAlmacen = almacenes.length > 1 && albaranes.some((a) => a.almacenNombre);
  const columnas = useMemo<Columna<ResumenAlbaran>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));
    return [
      {
        clave: "marca", titulo: "", cabecera: (v: ResumenAlbaran[]) => <MarcaFilas claves={v.map((a) => a.id)} elegidos={elegidos} onMarcar={marcar} etiqueta="Elegir todos" />,
        render: (a: ResumenAlbaran) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[a.id]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Elegir ${a.numeroCompleto}`} /></span>,
      },
      { clave: "fecha", titulo: "Fecha", valor: (a) => a.fecha, render: (a) => fecha(a.fecha) },
      { clave: "numero", titulo: "Número", valor: (a) => a.numeroCompleto, render: (a) => <><strong className="mono entero">{a.numeroCompleto}</strong>{a.referencia && <span className="dato-menor">{a.referencia}</span>}</> },
      { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (a) => a.clienteNombre, render: (a) => <>{a.clienteNombre}{a.direccionEnvio && <span className="dato-menor dos-lineas" title={a.direccionEnvio}>{a.direccionEnvio}</span>}{a.facturarANombre && <span className="dato-menor">Se factura a {a.facturarANombre}</span>}</> },
      { clave: "paga", titulo: "Se factura a", soloExportar: true, valor: (a) => a.facturarANombre ?? "", render: () => null },
      { clave: "pedidos", titulo: "Pedido", valor: (a) => a.pedidos.map((p) => p.numero).join(", "), render: (a) => <DocumentosEnlazados documentos={a.pedidos} base="/pedidos-venta" /> },
      { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (a) => ESTADOS_ALBARAN[a.estado].nombre, render: (a) => <span className={`pill ${ESTADOS_ALBARAN[a.estado].clase}`}>{ESTADOS_ALBARAN[a.estado].nombre}</span> },
      { clave: "facturas", titulo: "Factura", valor: (a) => a.facturas.map((f) => f.numero).join(", "), render: (a) => <DocumentosEnlazados documentos={a.facturas} base="/facturas" /> },
      ...(conAlmacen ? [{ clave: "almacen", titulo: "Almacén", filtro: "opciones" as const, render: (a: ResumenAlbaran) => a.almacenNombre }] : []),
      { clave: "comercial", titulo: "Comercial", soloExportar: true, valor: (a) => a.comercialNombre ?? "", render: () => null },
      { clave: "transportista", titulo: "Transportista", soloExportar: true, valor: (a) => a.transportistaNombre ?? "", render: () => null },
      // Lo anulado no suma.
      { clave: "base", titulo: "Base", numerica: true, valor: (a) => (a.estado === "Anulado" ? 0 : a.base), suma: (t) => eur(t), render: (a) => (a.estado === "Anulado" ? <s className="muted">{eur(a.base)}</s> : <>{eur(a.base)}<EnSuMoneda divisa={a.divisa} importe={a.baseDivisa} />{a.sinPrecio > 0 && <span className="dato-menor mal">{a.sinPrecio === 1 ? "1 línea sin precio" : `${a.sinPrecio} líneas sin precio`}</span>}</>) },
      { clave: "pendiente", titulo: "Sin facturar", numerica: true, valor: (a) => a.basePendiente, suma: (t) => eur(t), render: (a) => (a.basePendiente !== 0 ? <><strong>{eur(a.basePendiente)}</strong><EnSuMoneda divisa={a.divisa} importe={a.basePendienteDivisa} /></> : "") },
    ];
  }, [conAlmacen, elegidos]);
  const tabla = useTabla(columnas, albaranes);

  return (
    <>
      <RutaFicha base="/albaranes" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaAlbaranVenta key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevoAlbaranVenta key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecho={(a) => { toast(`Albarán ${a.numeroCompleto} hecho.`, "ok"); cargar(); abrir({ id: a.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Albaranes de venta</h1>
            <div className="acciones-lista">
              <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>
              {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
              {puede && ir && <button type="button" className="btn small secondary" onClick={() => ir("/facturacion-bloque")}>Facturar en bloque</button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo albarán</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar albaranes" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value as FiltrosAlbaranes["estado"] })}>
              <option value="">Todos los estados</option>
              <option value="pendientes">Con algo por facturar</option>
              {Object.entries(ESTADOS_ALBARAN).map(([valor, x]) => <option key={valor} value={valor}>{x.nombre}</option>)}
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
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más albaranes de los que caben. Acorta las fechas o busca algo concreto para verlos.</p>}
          {marcados.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los albaranes elegidos">
              <strong>{marcados.length === 1 ? "1 elegido" : `${marcados.length} elegidos`} · {eur(marcados.reduce((t, a) => t + a.basePendiente, 0))}</strong>
              {puede && porFacturar.length > 0 && <button type="button" className="btn small" disabled={!!impedimento} onClick={() => setFacturando(porFacturar)}>{porFacturar.length === marcados.length ? "Facturar" : `Facturar ${porFacturar.length} de los ${marcados.length}`}</button>}
              <DocumentosJuntos clase="albaran" documentos={marcados} />
              {puede && ir && marcados.some((a) => a.estado !== "Anulado") && <button type="button" className="btn small secondary" onClick={() => ir(rutaCartaDeAlbaranes(marcados.filter((a) => a.estado !== "Anulado").map((a) => a.id)))}>Carta de porte</button>}
              <button type="button" className="btn small terciario" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
              {puede && porFacturar.length > 0 && impedimento && <span className="mal">{impedimento}</span>}
            </div>
          )}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["albarán", "albaranes"]} exportarComo="albaranes-venta" claveFila={(a) => a.id} onFila={(a) => abrir(a)}
                vacio={Object.values(filtros).some(Boolean) ? "Ninguno coincide con la búsqueda." : "Aún no hay albaranes de venta."} />
            </div>
          )}
        </div>
      )}
      {facturando && (
        <FacturarAlbaranes albaranes={facturando} riesgo={riesgo} onCerrar={() => setFacturando(null)}
          onHechas={(f) => { setFacturando(null); setElegidos(new Set()); toast(facturasEmitidas(f), "ok"); cargar(); }} />
      )}
      {riesgo.dialogo}
    </>
  );
}
