import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import type { DocumentoAlmacen, MotivoAlmacen } from "../lib/documentosAlmacen";
import { cantidad, eur } from "../lib/format";
import { eurLinea, usePropuestaCompra } from "../lib/pedidosCompra";
import {
  claveDe, CRITERIOS, desgloseComprometido, esParaServir, formaDe, marcadaDeEntrada, notasEnCamino, porQue, redonda, resolver, textoForma,
  type Criterio, type Eleccion, type Permisos, type Reposicion as Fila, type Resuelto,
} from "../lib/reposicion";
import type { Proveedor } from "../lib/tipos";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { hoyIso } from "../lib/hoy";

interface EncargosGenerados { pedidos: { id: string; numeroCompleto: string }[]; errores?: string[]; }

const VISTAS = [
  { valor: "todo", nombre: "Todo", entra: () => true },
  { valor: "servir", nombre: "Para servir", entra: esParaServir },
  { valor: "niveles", nombre: "Por sus niveles", entra: (r: Fila) => !esParaServir(r) },
] as const;
type Vista = (typeof VISTAS)[number]["valor"];

const mensaje = (e: unknown) => (e instanceof Error ? e.message : "No se ha podido hacer.");

/**
 * Todo lo que hay que reponer, por almacén o en toda la empresa: lo que falta para los pedidos y la fabricación y lo que ha llegado a sus
 * niveles de stock. Se compra, se trae de otro almacén o se fabrica.
 */
export function Reposicion() {
  const toast = useToast();
  const permisos = useMemo<Permisos>(() => ({ comprar: sesion.tienePermiso("compra.gestionar"), traspasar: sesion.tienePermiso("inventario.gestionar"), fabricar: sesion.tienePermiso("produccion.gestionar") }), []);
  const [filas, setFilas] = useState<Fila[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [criterio, setCriterio] = useState<Criterio>("Habitual");
  const [vista, setVista] = useState<Vista>("todo");
  const [error, setError] = useState("");
  const [errores, setErrores] = useState<string[]>([]);
  const [sel, setSel] = useState<Set<string>>(new Set());
  const [elegido, setElegido] = useState<Record<string, Eleccion>>({});
  const [ocupado, setOcupado] = useState(false);
  const [preparados, setPreparados] = useState<DocumentoAlmacen[]>([]);

  const cargar = useCallback(() => {
    api.get<Fila[]>(`/compras/reposicion${criterio === "Habitual" ? "" : `?criterio=${criterio}`}`).then((r) => {
      setError("");
      setFilas(r);
      setElegido({});
      setSel(new Set(r.filter((x) => marcadaDeEntrada(x, permisos)).map(claveDe)));
    }).catch((e: Error) => setError(e.message));
  }, [criterio, permisos]);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then((p) => setProveedores(Array.isArray(p) ? p : [])).catch(() => setProveedores([]));
  }, []);

  const visibles = useMemo(() => (filas ?? []).filter(VISTAS.find((v) => v.valor === vista)!.entra), [filas, vista]);
  // Solo se hace lo que está marcado y a la vista.
  const marcadas = useMemo(() => visibles.filter((r) => sel.has(claveDe(r))).map((r) => ({ r, e: resolver(r, elegido[claveDe(r)], permisos) })).filter((x) => x.e.forma), [visibles, sel, elegido, permisos]);
  const compras = marcadas.filter((x) => x.e.forma?.tipo === "compra");
  const traspasos = marcadas.filter((x) => x.e.forma?.tipo === "traspaso");
  const fabricar = marcadas.filter((x) => x.e.forma?.tipo === "fabricar");
  const envios = useMemo(() => {
    const grupos = new Map<string, { clave: string; origenId: string; origen: string; destinoId: string; destino: string; lineas: { r: Fila; e: Resuelto }[] }>();
    for (const x of marcadas) {
      if (x.e.forma?.tipo !== "traspaso" || !x.r.almacenId) continue;
      const clave = `${x.e.forma.id}|${x.r.almacenId}`;
      const g = grupos.get(clave) ?? { clave, origenId: x.e.forma.id, origen: x.e.origen?.nombre ?? "otro almacén", destinoId: x.r.almacenId, destino: x.r.almacenNombre ?? "", lineas: [] };
      grupos.set(clave, { ...g, lineas: [...g.lineas, x] });
    }
    return [...grupos.values()].sort((a, b) => a.origen.localeCompare(b.origen, "es") || a.destino.localeCompare(b.destino, "es"));
  }, [marcadas]);

  // Lo que se compra, repartido como saldrán los pedidos: uno por proveedor y almacén de entrega.
  const pedidos = useMemo(() => {
    const grupos = new Map<string, { proveedorId: string; nombre: string; almacen: string | null; articulos: number; total: number }>();
    for (const { r, e } of marcadas) {
      if (e.forma?.tipo !== "compra") continue;
      const id = e.forma.id;
      const clave = `${id}|${r.almacenEntregaId ?? ""}`;
      const p = grupos.get(clave) ?? { proveedorId: id, nombre: e.oferta?.nombre ?? proveedores.find((x) => x.id === id)?.nombre ?? r.proveedorNombre ?? "Proveedor", almacen: r.almacenEntregaNombre, articulos: 0, total: 0 };
      grupos.set(clave, { ...p, articulos: p.articulos + 1, total: p.total + e.importe });
    }
    return [...grupos].map(([clave, p]) => ({ clave, ...p, minimo: proveedores.find((x) => x.id === p.proveedorId)?.pedidoMinimo ?? 0 }))
      .sort((a, b) => a.nombre.localeCompare(b.nombre, "es") || (a.almacen ?? "").localeCompare(b.almacen ?? "", "es"));
  }, [marcadas, proveedores]);

  function alternar(clave: string) {
    setSel((prev) => { const n = new Set(prev); if (n.has(clave)) n.delete(clave); else n.add(clave); return n; });
  }
  function elegirForma(clave: string, texto: string) {
    setElegido((prev) => ({ ...prev, [clave]: { forma: formaDe(texto) } }));
    setSel((prev) => { const n = new Set(prev); if (texto) n.add(clave); else n.delete(clave); return n; });
  }

  /** Comprueba las cantidades, hace lo que se le diga y vuelve a calcular lo que falta. */
  async function hacer(lineas: { r: Fila; e: Resuelto }[], accion: () => Promise<void>) {
    const sinCantidad = lineas.find((x) => x.e.cantidad <= 0);
    if (sinCantidad) { toast(`Indica cuánto se repone de ${sinCantidad.r.nombre}, o desmárcalo.`, "err"); return; }
    setOcupado(true);
    setErrores([]);
    setPreparados([]);
    await accion().catch((e: unknown) => toast(mensaje(e), "err"));
    setOcupado(false);
    cargar();
  }

  const comprar = () => hacer(compras, async () => {
    const r = await api.post<EncargosGenerados>("/compras/reposicion/generar", {
      criterio, encargos: compras.map(({ r: f, e }) => ({ productoId: f.productoId, almacenId: f.almacenId, proveedorId: e.forma?.tipo === "compra" ? e.forma.id : null, cantidad: e.cantidad })),
    });
    setErrores(r.errores ?? []);
    if (r.pedidos.length > 0) toast(r.pedidos.length === 1 ? `Creado el pedido ${r.pedidos[0].numeroCompleto}, en borrador.` : `Creados en borrador los pedidos ${r.pedidos.map((p) => p.numeroCompleto).join(", ")}.`, "ok");
    else toast("No se ha creado ningún pedido: lo que faltaba ya está cubierto.", "err");
  });

  /** Uno detrás de otro, para decir cuál no se ha podido. */
  async function deUnoEnUno(lineas: { r: Fila; e: Resuelto }[], enviar: (r: Fila, e: Resuelto) => Promise<unknown>, hecho: (n: number) => string) {
    const fallos: string[] = [];
    for (const { r, e } of lineas) await enviar(r, e).catch((x: unknown) => fallos.push(`${r.nombre}: ${mensaje(x)}`));
    setErrores(fallos);
    if (fallos.length < lineas.length) toast(hecho(lineas.length - fallos.length), "ok");
  }
  /** Un traspaso en borrador por cada almacén del que sale y al que va: se envía cuando se carga. */
  const prepararTraspasos = () => hacer(traspasos, async () => {
    const motivos = await api.get<MotivoAlmacen[]>("/inventario/motivos");
    const motivo = motivos.find((m) => m.codigo === "REPONER" && m.activo && m.paraTraspasos) ?? motivos.find((m) => m.activo && m.paraTraspasos);
    if (!motivo) throw new Error("No hay ningún motivo de almacén para traspasos: dalo de alta en Motivos de almacén.");
    const [hechos, fallos]: [DocumentoAlmacen[], string[]] = [[], []];
    for (const g of envios) {
      await api.post<DocumentoAlmacen>("/inventario/documentos", {
        tipo: "Traspaso", almacenId: g.origenId, almacenDestinoId: g.destinoId, recepcionAparte: true, motivoId: motivo.id,
        lineas: g.lineas.map(({ r, e }) => ({ productoId: r.productoId, cantidad: e.cantidad, exacta: false })),
      }).then((d) => hechos.push(d)).catch((x: unknown) => fallos.push(`De ${g.origen} a ${g.destino}: ${mensaje(x)}`));
    }
    setErrores(fallos);
    setPreparados(hechos);
  });
  const mandarFabricar = () => hacer(fabricar, () => deUnoEnUno(fabricar, (r, e) => api.post("/produccion/ordenes", { productoId: r.productoId, cantidad: e.cantidad, almacenId: r.almacenFabricacionId }),
    (n) => (n === 1 ? "Orden de fabricación creada." : `${n} órdenes de fabricación creadas.`)));

  const conAlmacen = (filas ?? []).some((r) => r.almacenId || r.almacenEntregaNombre);
  return (
    <div>
      <div className="cabecera-lista">
        <h1>Reposición</h1>
        <div className="acciones-lista">
          {fabricar.length > 0 && <button className="btn secondary" onClick={mandarFabricar} disabled={ocupado}>{fabricar.length === 1 ? "Crear la orden de fabricación" : `Crear ${fabricar.length} órdenes de fabricación`}</button>}
          {envios.length > 0 && <button className="btn secondary" onClick={prepararTraspasos} disabled={ocupado}>{envios.length === 1 ? "Preparar el traspaso" : `Preparar ${envios.length} traspasos`}</button>}
          {permisos.comprar && <button className="btn" onClick={comprar} disabled={pedidos.length === 0 || ocupado}>{pedidos.length > 1 ? `Crear ${pedidos.length} pedidos` : "Crear pedido"}</button>}
        </div>
      </div>
      <div className="filtro-criterio">
        <div className="segmentado" role="group" aria-label="Qué se repone">
          {VISTAS.map((v) => (
            <button key={v.valor} type="button" className={vista === v.valor ? "activo" : ""} aria-pressed={vista === v.valor} onClick={() => setVista(v.valor)}>
              {v.nombre}{filas && <> <span className="cuenta">{filas.filter(v.entra).length}</span></>}
            </button>
          ))}
        </div>
        <label htmlFor="ap_criterio">Comprar a</label>
        <select id="ap_criterio" value={criterio} onChange={(e) => setCriterio(e.target.value as Criterio)}>
          {CRITERIOS.map((c) => (<option key={c.valor} value={c.valor}>{c.nombre}</option>))}
        </select>
        {sesion.tienePermiso("inventario.leer") && <Link to="/niveles-stock">Ver los niveles de stock</Link>}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {errores.length > 0 && (
        <div className="aviso error" role="alert">
          Esto no se ha podido hacer:
          <ul>{errores.map((e) => (<li key={e}>{e}</li>))}</ul>
        </div>
      )}
      {preparados.length > 0 && (
        <div className="aviso ok" role="status">
          {preparados.length === 1 ? "Traspaso preparado, en borrador. Al cargarlo, ábrelo y envíalo:" : "Traspasos preparados, en borrador. Al cargarlos, ábrelos y envíalos:"}
          <ul>{preparados.map((d) => <li key={d.id}><Link to={`/traspasos/${d.id}`}>De {d.almacen} a {d.almacenDestino}</Link></li>)}</ul>
        </div>
      )}
      {filas === null && !error && <p className="vacio-ficha">Cargando…</p>}
      {filas && filas.length === 0 && <p className="vacio-ficha">No hay nada que reponer: con lo que hay y lo que está en camino se sirve lo pedido y ningún artículo baja de sus niveles.</p>}
      {filas && filas.length > 0 && visibles.length === 0 && <p className="vacio-ficha">{vista === "servir" ? "No falta nada para servir." : "Ningún artículo ha bajado de sus niveles."}</p>}
      {visibles.length > 0 && (
        <>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha tabla-lineas tabla-encargos" aria-label="Lo que hay que reponer">
              <thead>
                <tr>
                  <th aria-label="Reponer" />
                  <th>Artículo</th>
                  <th className="num">Hay</th>
                  <th className="num">Comprometido</th>
                  <th className="num">En camino</th>
                  <th className="num">Falta</th>
                  <th>Cómo</th>
                  <th className="num">Cantidad</th>
                  <th className="num">Importe</th>
                </tr>
              </thead>
              <tbody>
                {visibles.map((r) => {
                  const clave = claveDe(r);
                  return (
                    <FilaReposicion key={clave} fila={r} eleccion={elegido[clave]} permisos={permisos} marcado={sel.has(clave)} proveedores={proveedores} conAlmacen={conAlmacen} onAlternar={() => alternar(clave)}
                      onForma={(f) => elegirForma(clave, f)} onEleccion={(e) => setElegido((prev) => ({ ...prev, [clave]: { ...prev[clave], ...e } }))} />
                  );
                })}
              </tbody>
            </table>
          </div>
          {pedidos.length > 0 && (
            <>
              <h2 className="seccion-ficha">{pedidos.length === 1 ? "Se creará un pedido" : `Se crearán ${pedidos.length} pedidos`}</h2>
              <ul className="resumen-pedidos" aria-label="Pedidos que se crearán">
                {pedidos.map((p) => (
                  <li key={p.clave}>
                    <div><strong>{p.nombre}</strong>{p.almacen && <span className="dato-menor">Para {p.almacen}</span>}</div>
                    <span>{cantidadCon(p.articulos, "artículo")}</span>
                    <span className="importe">{eur(p.total)}</span>
                    {p.minimo > p.total && <span className="mal">Su pedido mínimo es de {eur(p.minimo)}: faltan {eur(p.minimo - p.total)}.</span>}
                  </li>
                ))}
              </ul>
            </>
          )}
        </>
      )}
    </div>
  );
}

function FilaReposicion({ fila: r, eleccion, permisos, marcado, proveedores, conAlmacen, onAlternar, onForma, onEleccion }: {
  fila: Fila; eleccion: Eleccion | undefined; permisos: Permisos; marcado: boolean; proveedores: Proveedor[]; conAlmacen: boolean; onAlternar: () => void; onForma: (forma: string) => void;
  onEleccion: (e: Eleccion) => void;
}) {
  const e = resolver(r, eleccion, permisos);
  const proveedorId = e.forma?.tipo === "compra" ? e.forma.id : "";
  // Otra cantidad puede tener otro precio, y de quien no ha hecho oferta no se sabe hasta preguntarlo.
  const preguntar = proveedorId && e.cantidad > 0 && (eleccion?.cantidad !== undefined || (eleccion?.forma && !e.oferta));
  usePropuestaCompra(preguntar ? { productoId: r.productoId, proveedorId, cantidad: e.cantidad, unidad: e.unidad, fecha: hoyIso() } : null,
    (p) => p && onEleccion({ precio: p.precioNeto }));
  const otros = proveedores.filter((p) => p.activo !== false && !r.ofertas.some((o) => o.proveedorId === p.id));
  const plazo = !proveedorId ? 0 : e.oferta ? e.oferta.plazoEntregaDias : proveedores.find((p) => p.id === proveedorId)?.plazoEntregaDias ?? 0;
  const paraDonde = r.almacenNombre ? `${r.nombre} en ${r.almacenNombre}` : r.nombre;
  const sinOrigen = r.reponer === "Traspaso" && r.cantidadTraspaso <= 0;
  return (
    <tr className={marcado && e.forma ? undefined : "fila-apagada"}>
      <td><input type="checkbox" disabled={!e.forma} checked={marcado && !!e.forma} onChange={onAlternar} aria-label={`Reponer ${paraDonde}`} /></td>
      <td data-titulo="Artículo" className="col-articulo"><div>
        <strong>{r.nombre}</strong>
        {conAlmacen && <span className="dato-menor">{r.almacenNombre ?? "Toda la empresa"}{!r.almacenId && r.almacenEntregaNombre && `, para entregar en ${r.almacenEntregaNombre}`}</span>}
        <span className={`dato-menor${esParaServir(r) ? " mal" : ""}`}>{porQue(r)}</span>
      </div></td>
      <td data-titulo="Hay" className="num con-nota">
        <div>{cantidad(r.fisico)}{r.noServible > 0 && <span className="dato-menor mal">{cantidad(r.noServible)} sin poder servirse</span>}{r.coberturaDias !== null && r.coberturaDias > 0 && <span className="dato-menor">para {r.coberturaDias === 1 ? "un día" : `${redonda(r.coberturaDias)} días`}</span>}</div>
      </td>
      <td data-titulo="Comprometido" className="num con-nota"><div>{cantidad(r.ventas + r.produccion + r.reservado + r.paraTraspasar)}{desgloseComprometido(r) && <span className="dato-menor">{desgloseComprometido(r)}</span>}</div></td>
      <td data-titulo="En camino" className="num con-nota"><div>{cantidad(r.porRecibir + r.enFabricacion + r.enTraspaso)}{notasEnCamino(r).map((n) => (<span key={n} className="dato-menor">{n}</span>))}</div></td>
      <td data-titulo="Falta" className="num">{cantidadCon(r.cantidad, r.unidad)}</td>
      <td data-titulo="Cómo">
        <div>
          <select aria-label={`Cómo se repone ${paraDonde}`} value={textoForma(e.forma)} onChange={(x) => onForma(x.target.value)}>
            {(!e.forma || !marcado) && <option value="">Sin reponer</option>}
            {permisos.traspasar && r.otrosAlmacenes.length > 0 && (
              <optgroup label="Traer de otro almacén">
                {r.otrosAlmacenes.map((a) => (<option key={a.almacenId} value={`traspaso:${a.almacenId}`}>De {a.nombre} · {cantidadCon(a.libre, r.unidad)} libres</option>))}
              </optgroup>
            )}
            {permisos.fabricar && r.sePuedeFabricar && r.almacenFabricacionId && <option value="fabricar">Fabricarlo</option>}
            {permisos.comprar && r.ofertas.length > 0 && (
              <optgroup label="Comprar">
                {r.ofertas.map((o) => (<option key={o.proveedorId} value={`compra:${o.proveedorId}`}>{o.nombre} · {cantidadCon(o.cantidad, o.unidad)} a {eurLinea(o.precio)}{o.habitual ? " · habitual" : ""}</option>))}
              </optgroup>
            )}
            {permisos.comprar && otros.length > 0 && (
              <optgroup label="Comprar sin condiciones para este artículo">
                {otros.map((p) => (<option key={p.id} value={`compra:${p.id}`}>{p.nombre}</option>))}
              </optgroup>
            )}
          </select>
          {plazo > 0 && <span className="dato-menor">Llega en {cantidadCon(plazo, "día")}</span>}
          {r.aviso && <span className="dato-menor mal">{r.aviso}</span>}
          {sinOrigen && !e.forma && <span className="dato-menor">Se trae de otro almacén, que hoy no tiene.</span>}
          {e.origen && e.cantidad < r.porPedir && <span className="dato-menor">{e.cantidad >= e.origen.libre && "No hay más libre: "}{e.cantidad >= e.origen.libre ? "faltarán" : "Faltarán"} {cantidadCon(r.porPedir - e.cantidad, r.unidad)}.</span>}
        </div>
      </td>
      <td data-titulo="Cantidad" className="num">
        {e.forma && (
          <div className="cantidad-unidad">
            <input className="num" type="number" step="any" min="0" aria-label={`Cantidad de ${paraDonde}`} value={eleccion?.cantidad ?? String(e.cantidad)} onChange={(x) => onEleccion({ cantidad: x.target.value })} />
            <span title={e.factor !== 1 ? `${e.unidad} de ${cantidadCon(e.factor, r.unidad)}` : undefined}>{unidadPara(e.cantidad, e.unidad)}</span>
          </div>
        )}
      </td>
      <td data-titulo="Importe" className="num">
        {proveedorId && <div>{eur(e.importe)}<span className="dato-menor">a {eurLinea(e.precio)}{(e.oferta?.deFicha ?? true) ? ", el de la ficha" : ""}</span></div>}
      </td>
    </tr>
  );
}
