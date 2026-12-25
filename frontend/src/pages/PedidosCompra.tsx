import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import type { Almacen } from "../lib/movimientosStock";
import {
  ESTADOS_FILTRO_COMPRA, filtrosCompraApi, filtrosDeCompra, situacionDeCompra, type FiltrosPedidosCompra, type ListaPedidosCompra, type ResumenPedidoCompra,
} from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { FichaPedidoCompra } from "./FichaPedidoCompra";
import { NuevoPedidoCompra } from "./NuevoPedidoCompra";

const unaLinea = (nombre: string | null | undefined) => nombre && <span className="una-linea" title={nombre}>{nombre}</span>;
const ENVIADO = { No: "", Si: "Enviado", Cambiado: "Modificado tras el envío" };

/** Los pedidos de compra: qué se ha pedido a los proveedores, para cuándo y qué falta por recibir o facturar. Cada uno se abre a página completa (/pedidos-compra/{id}). */
export function PedidosCompra() {
  const toast = useToast();
  const inicial = useConsulta();
  const ir = useIr();
  const [lista, setLista] = useState<ListaPedidosCompra | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosPedidosCompra>(() => filtrosDeCompra(inicial));
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [compradores, setCompradores] = useState<Opcion[]>([]);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const puede = sesion.tienePermiso("compra.gestionar");

  const consulta = consultaDe(filtrosCompraApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaPedidosCompra>(`/compras/pedidos/lista${consulta}`)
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
  useEffect(() => {
    void leerAlmacenes().then(setAlmacenes);
    api.get<Opcion[]>("/compras/pedidos/compradores").then((l) => setCompradores(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);

  const pedidos = useMemo(() => lista?.pedidos ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && pedidos, {
    // La ficha lee el pedido entero, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosPedidosCompra>) => {
    setFiltros((f) => ({ ...f, ...cambio }));
    setElegidos(new Set());
  };
  const columnas = useMemo<Columna<ResumenPedidoCompra>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));
    return [
      {
        clave: "marca", titulo: "", cabecera: (visibles) => <MarcaFilas claves={visibles.map((p) => p.id)} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" />,
        render: (p) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[p.id]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${p.numeroCompleto}`} /></span>,
      },
      { clave: "fecha", titulo: "Fecha", valor: (p) => p.fecha, render: (p) => fecha(p.fecha) },
      { clave: "numero", titulo: "Número", valor: (p) => p.numeroCompleto, render: (p) => <><strong className="mono entero">{p.numeroCompleto}</strong>{p.referencia && <span className="dato-menor entero">{p.referencia}</span>}</> },
      { clave: "proveedor", titulo: "Proveedor", minimo: 150, valor: (p) => p.proveedorNombre, render: (p) => p.proveedorNombre },
      { clave: "referencia", titulo: "Referencia del proveedor", soloExportar: true, valor: (p) => p.referencia ?? "", render: () => null },
      { clave: "entrega", titulo: "Entrega", valor: (p) => p.fechaPrevista ?? "", render: (p) => (p.fechaPrevista ? <>{fecha(p.fechaPrevista)}{p.retrasado && <span className="dato-menor mal">Con retraso</span>}</> : "") },
      {
        clave: "estado", titulo: "Estado", filtro: "opciones", valor: (p) => situacionDeCompra(p).nombre,
        render: (p) => <><span className={`pill ${situacionDeCompra(p).clase}`}>{situacionDeCompra(p).nombre}</span>{p.enviado !== "No" && <span className={`dato-menor${p.enviado === "Cambiado" ? " mal" : ""}`}>{ENVIADO[p.enviado]}</span>}</>,
      },
      { clave: "enviado", titulo: "Envío", soloExportar: true, valor: (p) => ENVIADO[p.enviado], render: () => null },
      { clave: "comprador", titulo: "Comprador", filtro: "opciones", soloExportar: compradores.length < 2, valor: (p) => p.compradorNombre ?? "", render: (p) => unaLinea(p.compradorNombre) },
      { clave: "almacen", titulo: "Almacén", soloExportar: true, valor: (p) => p.almacenNombre ?? "", render: () => null }, // Se busca arriba.
      { clave: "pago", titulo: "Forma de pago", soloExportar: true, valor: (p) => p.formaPagoNombre ?? "", render: () => null },
      // Lo cancelado no suma.
      { clave: "base", titulo: "Base", numerica: true, valor: (p) => (p.situacion === "Cancelado" ? 0 : p.base), suma: (t) => eur(t), render: (p) => (p.situacion === "Cancelado" ? <s className="muted">{eur(p.base)}</s> : <>{eur(p.base)}<EnSuMoneda divisa={p.divisa} importe={p.baseDivisa} /></>) },
      { clave: "recibir", titulo: "Por recibir", numerica: true, valor: (p) => p.porRecibir, suma: (t) => eur(t), render: (p) => (p.porRecibir !== 0 ? <strong>{eur(p.porRecibir)}</strong> : "") },
      { clave: "facturar", titulo: "Por facturar", numerica: true, valor: (p) => p.porFacturar, suma: (t) => eur(t), render: (p) => (p.porFacturar !== 0 ? eur(p.porFacturar) : "") },
    ];
  }, [elegidos, compradores.length]);
  const tabla = useTabla(columnas, pedidos);
  const marcados = pedidos.filter((p) => elegidos.has(p.id));
  // Un albarán es de un solo proveedor.
  const recibibles = marcados.filter((p) => !p.recibidoCompleto && !["Borrador", "PendienteAprobacion", "Cancelado"].includes(p.situacion));
  const deUnProveedor = recibibles.length > 0 && !!recibibles[0].proveedorId && recibibles.every((p) => p.proveedorId === recibibles[0].proveedorId);

  return (
    <>
      <RutaFicha base="/pedidos-compra" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaPedidoCompra key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevoPedidoCompra key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar}
            onHecho={(p) => {
              toast(p.estado === "Borrador" ? `Pedido ${p.numeroCompleto} guardado en borrador.` : p.estado === "PendienteAprobacion" ? `Pedido ${p.numeroCompleto} pendiente de aprobación.` : `Pedido ${p.numeroCompleto} confirmado.`, "ok");
              cargar();
              abrir({ id: p.id });
            }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Pedidos de compra</h1>
            <div className="acciones-lista">{puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo pedido</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar pedidos" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value })}>
              <option value="">Todos los estados</option>
              {ESTADOS_FILTRO_COMPRA.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            {almacenes.length > 1 && (
              <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
                <option value="">Todos los almacenes</option>
                {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
              </select>
            )}
            {compradores.length > 1 && (
              <select aria-label="Comprador" value={filtros.compradorId} onChange={(e) => poner({ compradorId: e.target.value })}>
                <option value="">Todos los compradores</option>
                {compradores.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            <label className="entre-fechas">Entrega hasta <input type="date" value={filtros.entregaHasta} onChange={(e) => poner({ entregaHasta: e.target.value })} /></label>
          </div>
          {marcados.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los pedidos seleccionados">
              <strong>{marcados.length} {marcados.length === 1 ? "seleccionado" : "seleccionados"} · {eur(redondear(marcados.reduce((t, p) => t + p.base, 0), 2))}</strong>
              {puede && ir && deUnProveedor && <button type="button" className="btn small" onClick={() => ir(`/albaranes-compra/nuevo?pedidos=${recibibles.map((p) => p.id).join(",")}`)}>Nuevo albarán</button>}
              <DocumentosJuntos clase="pedidoCompra" sinEnviar={!puede} documentos={marcados.map((p) => ({ id: p.id, numeroCompleto: p.numeroCompleto, clienteNombre: p.proveedorNombre }))} onIntento={cargar} />
              <button type="button" className="btn small ghost" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["pedido", "pedidos"]} exportarComo="pedidos-compra" claveFila={(p) => p.id} onFila={(p) => abrir(p)}
                vacio={Object.values(filtros).some(Boolean) ? "Sin resultados." : "No hay pedidos de compra."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
