import { useCallback, useEffect, useMemo, useState } from "react";
import { useParams } from "react-router-dom";
import { EnSuMoneda } from "../components/CampoDivisa";
import { CambiarPorFactura } from "../components/CambiarPorFactura";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import {
  filtrosApi, loQueSuma, filtrosDeConsulta, noCuenta, nombreTipoFactura, SITUACIONES_FILTRO_FACTURA, situacionFactura, TIPOS_FILTRO_FACTURA, unosCuantos, type FacturaEnLista, type FiltrosFacturas, type ListaFacturas,
} from "../lib/facturas";
import { eur, fecha } from "../lib/format";
import { rutaRectificar } from "../lib/rectificar";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { estadoRemision } from "../lib/verifactu";
import { FichaFactura } from "./FichaFactura";
import { NuevaFactura, type FacturaHecha } from "./NuevaFactura";
import { RectificarFactura } from "./RectificarFactura";

/** Las facturas emitidas: qué se ha facturado, a quién y qué falta por cobrar. Cada una se abre a página completa (/facturas/{id}) y se corrige en la suya (/facturas/{id}/rectificar). */
export function Facturas() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const { id: abierta, accion } = useParams();
  const [lista, setLista] = useState<ListaFacturas | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosFacturas>(() => filtrosDeConsulta(inicial));
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const puede = sesion.tienePermiso("factura.emitir");

  const consulta = consultaDe(filtrosApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaFacturas>(`/facturas/lista${consulta}`)
      .then((l) => { if (vigente) { setLista({ facturas: l?.facturas ?? [], hayMas: !!l?.hayMas }); setError(""); } })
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
  useEffect(() => void api.get<Opcion[]>("/comerciales").then((l) => setComerciales(Array.isArray(l) ? l : [])).catch(() => undefined), []);

  const facturas = useMemo(() => lista?.facturas ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && facturas, {
    // La ficha lee la factura entera, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  // Se imprimen de la más antigua a la más nueva, al revés que en la lista.
  const juntas = facturas.filter((f) => elegidas.has(f.id)).reverse();
  // Con una sola rectificativa se corrigen varias facturas de un cliente en la misma moneda.
  const seCorrigen = juntas.length > 0 && juntas.every((f) => f.clienteId && f.clienteId === juntas[0].clienteId && (f.divisa ?? "EUR") === (juntas[0].divisa ?? "EUR") && (juntas.length === 1 || f.tipo !== "Simplificada")
    && !noCuenta(f) && (!f.ivaRecuperadoCon?.length || !!f.ivaRepercutidoCon?.length) && f.recuperaIva == null && f.total > 0);
  // Y los tickets, por una sola factura a nombre de quien la pide.
  const seCambian = juntas.length > 0 && juntas.every((f) => f.tipo === "Simplificada" && !noCuenta(f) && !f.canjeadaEn);
  const [canjear, setCanjear] = useState(false);
  const marcar = useCallback((claves: string[], si: boolean) => setElegidas((antes) => marcarFilas(antes, claves, si)), []);
  const poner = (cambio: Partial<FiltrosFacturas>) => setFiltros((f) => ({ ...f, ...cambio }));
  function hecha(f: FacturaHecha) {
    if (f.estado === "PendienteAprobacion") {
      toast(`Factura enviada a aprobación, de ${loQueSuma(f)}. Se emitirá al aprobarse.`, "ok");
      return cerrar();
    }
    toast(`Factura ${f.numeroCompleto} emitida.`, "ok");
    cargar();
    abrir({ id: f.id });
  }

  const conPedido = facturas.some((f) => f.pedidos?.length || f.referencia);
  const conPresupuesto = facturas.some((f) => f.presupuestos?.length);
  const conAlbaran = facturas.some((f) => f.albaranes?.length);
  const conRegistro = facturas.some((f) => f.registro);
  const columnas = useMemo<Columna<FacturaEnLista>[]>(() => [
    {
      clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={v.map((f) => f.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todas las facturas mostradas" />,
      render: (f) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[f.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${f.numeroCompleto}`} /></span>,
    },
    { clave: "fecha", titulo: "Emisión", valor: (f) => f.fechaEmision, render: (f) => fecha(f.fechaEmision) },
    { clave: "num", titulo: "Número", valor: (f) => f.numeroCompleto, render: (f) => <><strong className="mono entero">{f.numeroCompleto}</strong>{f.tipo !== "Ordinaria" && <span className="dato-menor">{nombreTipoFactura(f.tipo)}{!!f.corrige?.length && <> de <span className="mono">{unosCuantos(f.corrige)}</span></>}</span>}{!!f.tickets?.length && <span className="dato-menor">En canje de <span className="mono">{unosCuantos(f.tickets)}</span></span>}{f.canjeadaEn && <span className="dato-menor">En la factura <span className="mono">{f.canjeadaEn}</span></span>}{!!f.corregidaPor?.length && <span className="dato-menor">Corregida por <span className="mono">{unosCuantos(f.corregidaPor)}</span></span>}{!!f.ivaRecuperadoCon?.length && <span className="dato-menor">IVA recuperado con <span className="mono">{unosCuantos(f.ivaRecuperadoCon)}</span>{!!f.ivaRepercutidoCon?.length && <> y repercutido con <span className="mono">{unosCuantos(f.ivaRepercutidoCon)}</span></>}</span>}</> },
    { clave: "corrige", titulo: "Corrige a", soloExportar: true, valor: (f) => (f.corrige ?? []).join(", "), render: () => null },
    { clave: "corregida", titulo: "Corregida por", soloExportar: true, valor: (f) => (f.corregidaPor ?? []).join(", "), render: () => null },
    { clave: "tickets", titulo: "En canje de", soloExportar: true, valor: (f) => (f.tickets ?? []).join(", "), render: () => null },
    { clave: "canjeada", titulo: "En la factura", soloExportar: true, valor: (f) => f.canjeadaEn ?? "", render: () => null },
    { clave: "recuperado", titulo: "IVA recuperado con", soloExportar: true, valor: (f) => (f.ivaRecuperadoCon ?? []).join(", "), render: () => null },
    { clave: "tipo", titulo: "Tipo", soloExportar: true, valor: (f) => nombreTipoFactura(f.tipo), render: () => null }, // Se busca arriba.
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (f) => f.clienteNombre, render: (f) => <>{f.clienteNombre}{!!f.entregadoA?.length && <span className="dato-menor">Entregado a {f.entregadoA.length > 2 ? `${f.entregadoA.length} clientes` : f.entregadoA.join(" y ")}</span>}</> },
    { clave: "recibe", titulo: "Entregado a", soloExportar: true, valor: (f) => (f.entregadoA ?? []).join(", "), render: () => null },
    { clave: "nif", titulo: "NIF", soloExportar: true, valor: (f) => f.clienteNif ?? "", render: () => null },
    ...(conPedido ? [{
      clave: "pedidos", titulo: "Pedido", valor: (f: FacturaEnLista) => [...(f.pedidos ?? []), f.referencia ?? ""].filter(Boolean).join(" "),
      render: (f: FacturaEnLista) => <><span className="mono">{unosCuantos(f.pedidos)}</span>{f.referencia && <span className="dato-menor">Ref. cliente {f.referencia}</span>}</>,
    }] : []),
    ...(conPresupuesto ? [{ clave: "presupuestos", titulo: "Presupuesto", valor: (f: FacturaEnLista) => (f.presupuestos ?? []).join(" "), render: (f: FacturaEnLista) => <span className="mono">{unosCuantos(f.presupuestos)}</span> }] : []),
    ...(conAlbaran ? [{ clave: "albaranes", titulo: "Albarán", valor: (f: FacturaEnLista) => (f.albaranes ?? []).join(" "), render: (f: FacturaEnLista) => <span className="mono">{unosCuantos(f.albaranes)}</span> }] : []),
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (f) => situacionFactura(f).nombre, render: (f) => {
      const s = situacionFactura(f), e = f.registro && estadoRemision(f.registro.estado);
      return <><span className={`pill ${s.clase}`}>{s.nombre}</span>{e && <span className={`dato-menor${f.registro!.estado === "Rechazado" ? " mal" : ""}`}>AEAT: {e.nombre.toLowerCase()}</span>}</>;
    } },
    ...(conRegistro ? [{ clave: "aeat", titulo: "Registro AEAT", soloExportar: true, valor: (f: FacturaEnLista) => (f.registro ? estadoRemision(f.registro.estado).nombre : ""), render: () => null }] : []),
    { clave: "vence", titulo: "Vence", valor: (f) => f.proximoVencimiento ?? "", render: (f) => (f.proximoVencimiento ? <span className={f.situacion === "Vencida" ? "mal" : undefined}>{fecha(f.proximoVencimiento)}</span> : "") },
    { clave: "pago", titulo: "Forma de pago", soloExportar: true, valor: (f) => f.formaPagoNombre ?? "", render: () => null },
    { clave: "comercial", titulo: "Comercial", soloExportar: true, valor: (f) => f.comercialNombre ?? "", render: () => null },
    { clave: "enviada", titulo: "Enviada", soloExportar: true, valor: (f) => (f.enviadaEn ? fecha(f.enviadaEn) : ""), render: () => null },
    { clave: "base", titulo: "Base", soloExportar: true, numerica: true, valor: (f) => f.baseImponible, render: () => null },
    {
      clave: "total", titulo: "Total", numerica: true, valor: (f) => (noCuenta(f) ? 0 : f.total), suma: (t) => eur(t),
      render: (f) => (f.situacion === "EnTickets" ? <span className="muted">{eur(f.total)}</span> : f.situacion === "Anulada" || f.situacion === "Rectificada" ? <s className="muted">{eur(f.total)}</s> : <><strong>{eur(f.total)}</strong><EnSuMoneda divisa={f.divisa} importe={f.totalDivisa} /></>),
    },
    { clave: "pendiente", titulo: "Pendiente", numerica: true, valor: (f) => f.pendiente, suma: (t) => eur(t), render: (f) => (f.pendiente ? <>{eur(f.pendiente)}<EnSuMoneda divisa={f.divisa} importe={f.pendienteDivisa} /></> : "") },
  ], [conPedido, conPresupuesto, conAlbaran, conRegistro, elegidas, marcar]);
  const tabla = useTabla(columnas, facturas);

  return (
    <>
      <RutaFicha base="/facturas" {...ruta} />
      {accion === "rectificar" && abierta && ir ? (
        <FichaEnPagina>
          <RectificarFactura key={abierta + inicial.toString()} facturas={[abierta, ...inicial.getAll("con")]} onCerrar={() => ir(`/facturas/${abierta}`)}
            onHecha={(f) => { toast(`Rectificativa ${f.numeroCompleto} emitida.`, "ok"); setElegidas(new Set()); cargar(); ir(`/facturas/${f.id}`); }} />
        </FichaEnPagina>
      ) : ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaFactura key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaFactura key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecha={hecha} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Facturas</h1>
            <div className="acciones-lista">
              {puede && ir && <button type="button" className="btn small secondary" onClick={() => ir("/facturacion-bloque")}>Facturar albaranes en bloque</button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva factura</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar facturas" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
              <option value="">Cobradas y pendientes</option>
              {SITUACIONES_FILTRO_FACTURA.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            <select aria-label="Tipo" value={filtros.tipo} onChange={(e) => poner({ tipo: e.target.value })}>
              <option value="">Todos los tipos</option>
              {TIPOS_FILTRO_FACTURA.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            {comerciales.length > 0 && (
              <select aria-label="Comercial" value={filtros.comercialId} onChange={(e) => poner({ comercialId: e.target.value })}>
                <option value="">Todos los comerciales</option>
                {comerciales.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            {filtros.clienteId && <button type="button" className="btn small terciario" onClick={() => poner({ clienteId: "" })}>Ver las de todos los clientes</button>}
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {juntas.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con las facturas seleccionadas">
              <strong>{juntas.length === 1 ? "1 seleccionada" : `${juntas.length} seleccionadas`} · {eur(juntas.reduce((t, f) => t + (f.situacion === "EnTickets" ? 0 : f.total), 0))}</strong>
              <DocumentosJuntos clase="factura" documentos={juntas} />
              {puede && ir && seCorrigen && <button type="button" className="btn small secondary" onClick={() => ir(rutaRectificar(juntas.map((f) => f.id)))}>{juntas.length === 1 ? "Rectificar" : "Rectificar juntas"}</button>}
              {puede && seCambian && <button type="button" className="btn small secondary" onClick={() => setCanjear(true)}>{juntas.length === 1 ? "Crear factura" : "Facturar seleccionados"}</button>}
              <button type="button" className="btn small terciario" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
            </div>
          )}
          {canjear && (
            <CambiarPorFactura tickets={juntas.map((f) => ({ id: f.id, numero: f.numeroCompleto, fecha: f.fechaEmision, clienteId: f.clienteId, cliente: f.clienteId ? f.clienteNombre : null, total: f.total }))}
              onHecha={() => { setElegidas(new Set()); cargar(); }} onCerrar={() => setCanjear(false)} />
          )}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["factura", "facturas"]} exportarComo="facturas" claveFila={(f) => f.id} onFila={(f) => abrir(f)}
                vacio={Object.values(filtros).some(Boolean) ? "Sin resultados." : "No hay facturas."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
