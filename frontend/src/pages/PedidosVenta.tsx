import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import type { Almacen } from "../lib/movimientosStock";
import { conRetraso, ESTADOS_FILTRO_PEDIDO, filtrosApi, filtrosDeConsulta, nombreVia, situacionDe, type FiltrosPedidos, type ListaPedidos, type ResumenPedido } from "../lib/pedidosVenta";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaPedidoVenta } from "./FichaPedidoVenta";
import { NuevoPedidoVenta } from "./NuevoPedidoVenta";

const unaLinea = (nombre: string | null | undefined) => nombre && <span className="una-linea" title={nombre}>{nombre}</span>;

/** Los pedidos de venta: qué han pedido los clientes, para cuándo y qué falta por entregar o facturar. Cada uno se abre a página completa (/pedidos-venta/{id}). */
export function PedidosVenta() {
  const toast = useToast();
  const inicial = useConsulta();
  const ir = useIr();
  const [lista, setLista] = useState<ListaPedidos | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosPedidos>(() => filtrosDeConsulta(inicial));
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const puede = sesion.tienePermiso("factura.emitir");

  const consulta = consultaDe(filtrosApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaPedidos>(`/pedidos-venta/lista${consulta}`)
      .then((l) => { if (vigente) { setLista({ pedidos: l?.pedidos ?? [], hayMas: !!l?.hayMas }); setError(""); } })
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

  const pedidos = useMemo(() => lista?.pedidos ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && pedidos, {
    // La ficha lee el pedido entero, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosPedidos>) => setFiltros((f) => ({ ...f, ...cambio }));
  const columnas = useMemo<Columna<ResumenPedido>[]>(() => [
    { clave: "fecha", titulo: "Fecha", valor: (p) => p.fecha, render: (p) => fecha(p.fecha) },
    { clave: "numero", titulo: "Número", valor: (p) => p.numeroCompleto, render: (p) => <><strong className="mono entero">{p.numeroCompleto}</strong>{p.referencia && <span className="dato-menor entero">{p.referencia}</span>}</> },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (p) => p.clienteNombre, render: (p) => <>{p.clienteNombre}{p.direccionEnvio && <span className="dato-menor dos-lineas" title={p.direccionEnvio}>{p.direccionEnvio}</span>}{p.facturarANombre && <span className="dato-menor">Se factura a {p.facturarANombre}</span>}</> },
    { clave: "paga", titulo: "Se factura a", soloExportar: true, valor: (p) => p.facturarANombre ?? "", render: () => null },
    { clave: "entrega", titulo: "Entrega", valor: (p) => p.fechaEntrega ?? "", render: (p) => (p.fechaEntrega ? <>{fecha(p.fechaEntrega)}{conRetraso(p) && <span className="dato-menor mal">Con retraso</span>}</> : "") },
    {
      clave: "estado", titulo: "Estado", filtro: "opciones", valor: (p) => situacionDe(p).nombre,
      render: (p) => <span className="pills"><span className={`pill ${situacionDe(p).clase}`}>{situacionDe(p).nombre}</span>{p.urgente && p.porServir > 0 && <span className="pill err">Urgente</span>}</span>,
    },
    { clave: "comercial", titulo: "Comercial", filtro: "opciones", valor: (p) => p.comercialNombre ?? "", render: (p) => unaLinea(p.comercialNombre) },
    { clave: "almacen", titulo: "Almacén", soloExportar: true, valor: (p) => p.almacenNombre ?? "", render: () => null }, // Se busca arriba.
    { clave: "urgente", titulo: "Urgente", soloExportar: true, valor: (p) => (p.urgente ? "Sí" : ""), render: () => null },
    { clave: "solicitado", titulo: "Solicitado por", soloExportar: true, valor: (p) => p.solicitadoPor ?? "", render: () => null },
    { clave: "via", titulo: "Ha llegado por", soloExportar: true, valor: (p) => nombreVia(p.via), render: () => null },
    { clave: "transportista", titulo: "Transportista", soloExportar: true, valor: (p) => p.transportistaNombre ?? "", render: () => null },
    { clave: "pago", titulo: "Forma de pago", soloExportar: true, valor: (p) => p.formaPagoNombre ?? "", render: () => null },
    // Lo cancelado no suma.
    { clave: "base", titulo: "Base", numerica: true, valor: (p) => (p.situacion === "Cancelado" ? 0 : p.base), suma: (t) => eur(t), render: (p) => (p.situacion === "Cancelado" ? <s className="muted">{eur(p.base)}</s> : <>{eur(p.base)}<EnSuMoneda divisa={p.divisa} importe={p.baseDivisa} /></>) },
    { clave: "servir", titulo: "Por servir", numerica: true, valor: (p) => p.porServir, suma: (t) => eur(t), render: (p) => (p.porServir !== 0 ? <strong>{eur(p.porServir)}</strong> : "") },
    { clave: "facturar", titulo: "Por facturar", numerica: true, valor: (p) => p.porFacturar, suma: (t) => eur(t), render: (p) => (p.porFacturar !== 0 ? eur(p.porFacturar) : "") },
  ], []);
  const tabla = useTabla(columnas, pedidos);

  return (
    <>
      <RutaFicha base="/pedidos-venta" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaPedidoVenta key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevoPedidoVenta key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar}
            onHecho={(p) => { toast(p.estado === "Borrador" ? `Pedido ${p.numeroCompleto} guardado en borrador.` : `Pedido ${p.numeroCompleto} confirmado.`, "ok"); cargar(); abrir({ id: p.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Pedidos de venta</h1>
            <div className="acciones-lista">
              {puede && ir && <button type="button" className="btn small secondary" onClick={() => ir("/entregas-bloque")}>Entregar en bloque</button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo pedido</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar pedidos" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value })}>
              <option value="">Todos los estados</option>
              {ESTADOS_FILTRO_PEDIDO.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            {almacenes.length > 1 && (
              <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
                <option value="">Todos los almacenes</option>
                {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            <label className="entre-fechas">Para entregar hasta <input type="date" value={filtros.entregaHasta} onChange={(e) => poner({ entregaHasta: e.target.value })} /></label>
            <label className="casilla"><input type="checkbox" checked={!!filtros.urgentes} onChange={(e) => poner({ urgentes: e.target.checked ? "true" : "" })} />Solo urgentes</label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más pedidos de los que caben. Acorta las fechas o busca algo concreto para verlos.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["pedido", "pedidos"]} exportarComo="pedidos-venta" claveFila={(p) => p.id} onFila={(p) => abrir(p)}
                vacio={Object.values(filtros).some(Boolean) ? "Ninguno coincide con la búsqueda." : "Aún no hay pedidos de venta."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
