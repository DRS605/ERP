import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/cartasPorte";
import { useToast } from "../lib/toast";
import { cantidad, eur } from "../lib/format";
import { eurLinea, usePropuestaCompra } from "../lib/pedidosCompra";
import type { Proveedor } from "../lib/tipos";
import { cantidadCon, unidadPara } from "../lib/unidades";

/** Lo que costaría pedir lo que falta a un proveedor: en su unidad, con su mínimo y sus múltiplos. */
interface Oferta {
  proveedorId: string; nombre: string; habitual: boolean; referencia: string | null; unidad: string; factor: number; cantidad: number; precio: number;
  /** El precio es el de la ficha del artículo: el proveedor no tiene uno suyo. */
  deFicha: boolean;
  plazoEntregaDias: number;
}
interface Necesidad {
  productoId: string; descripcion: string; demandaVenta: number; fisico: number; pendienteRecibir: number; aComprar: number;
  proveedorHabitualId: string | null;
  /** El que se propone según el criterio elegido; null si no hay a quién pedírselo. */
  proveedorId: string | null; proveedorNombre: string | null;
  unidad: string; unidadCompra: string; factorCompra: number; cantidadCompra: number; precioUnidadCompra: number; precioFicha: number;
  ofertas: Oferta[]; aviso: string | null;
}
interface EncargosGenerados { pedidos: { id: string; numeroCompleto: string }[]; sinProveedor: Necesidad[]; errores?: string[]; }

const CRITERIOS = [
  { valor: "Habitual", nombre: "El proveedor habitual" },
  { valor: "Precio", nombre: "El más barato" },
  { valor: "Plazo", nombre: "El que antes lo sirve" },
] as const;
type Criterio = (typeof CRITERIOS)[number]["valor"];

/** Lo que el usuario ha cambiado de lo propuesto para un artículo. */
interface Eleccion { proveedorId?: string; cantidad?: string; precio?: number; }

/** Cómo se encarga un artículo con lo elegido: a quién, cuánto y a qué precio (con descuentos, por su unidad). */
function encargo(n: Necesidad, e: Eleccion | undefined) {
  const proveedorId = e?.proveedorId ?? n.proveedorId ?? "";
  const oferta = n.ofertas.find((o) => o.proveedorId === proveedorId);
  const unidad = oferta?.unidad ?? n.unidadCompra;
  const factor = oferta?.factor ?? n.factorCompra;
  const propuesta = oferta?.cantidad ?? n.cantidadCompra;
  const escrita = e?.cantidad === undefined ? propuesta : Number(e.cantidad) || 0;
  const precio = e?.precio ?? oferta?.precio ?? n.precioFicha * factor;
  return { proveedorId, oferta, unidad, factor, cantidad: escrita, precio, importe: Math.round(escrita * precio * 100) / 100 };
}

export function Aprovisionamiento() {
  const toast = useToast();
  const [necesidades, setNecesidades] = useState<Necesidad[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [criterio, setCriterio] = useState<Criterio>("Habitual");
  const [error, setError] = useState("");
  const [errores, setErrores] = useState<string[]>([]);
  const [sel, setSel] = useState<Set<string>>(new Set());
  const [elegido, setElegido] = useState<Record<string, Eleccion>>({});
  const [generando, setGenerando] = useState(false);

  const cargar = useCallback(() => {
    api.get<Necesidad[]>(`/compras/necesidades-venta${criterio === "Habitual" ? "" : `?criterio=${criterio}`}`).then((n) => {
      setError("");
      setNecesidades(n.map((x) => ({ ...x, ofertas: x.ofertas ?? [] })));
      setElegido({});
      setSel(new Set(n.filter((x) => x.proveedorId).map((x) => x.productoId)));
    }).catch((e: Error) => setError(e.message));
  }, [criterio]);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then((p) => setProveedores(Array.isArray(p) ? p : [])).catch(() => setProveedores([]));
  }, []);

  // Lo marcado, repartido como saldrán los pedidos: uno por proveedor.
  const pedidos = useMemo(() => {
    const porProveedor = new Map<string, { nombre: string; articulos: number; total: number }>();
    for (const n of necesidades ?? []) {
      const e = encargo(n, elegido[n.productoId]);
      if (!sel.has(n.productoId) || !e.proveedorId) continue;
      const p = porProveedor.get(e.proveedorId) ?? { nombre: e.oferta?.nombre ?? proveedores.find((x) => x.id === e.proveedorId)?.nombre ?? n.proveedorNombre ?? "Proveedor", articulos: 0, total: 0 };
      porProveedor.set(e.proveedorId, { ...p, articulos: p.articulos + 1, total: p.total + e.importe });
    }
    return [...porProveedor].map(([id, p]) => ({ id, ...p, minimo: proveedores.find((x) => x.id === id)?.pedidoMinimo ?? 0 })).sort((a, b) => a.nombre.localeCompare(b.nombre, "es"));
  }, [necesidades, elegido, sel, proveedores]);

  function alternar(id: string) {
    setSel((prev) => { const n = new Set(prev); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  }
  function elegirProveedor(id: string, proveedorId: string) {
    setElegido((prev) => ({ ...prev, [id]: { proveedorId } }));
    setSel((prev) => { const n = new Set(prev); if (proveedorId) n.add(id); else n.delete(id); return n; });
  }

  async function generar() {
    const encargos = (necesidades ?? []).filter((n) => sel.has(n.productoId)).map((n) => ({ n, e: encargo(n, elegido[n.productoId]) }));
    const sinCantidad = encargos.find((x) => x.e.cantidad <= 0);
    if (sinCantidad) { toast(`Indica cuánto se pide de ${sinCantidad.n.descripcion}, o desmárcalo.`, "err"); return; }
    setGenerando(true);
    setErrores([]);
    const r = await api.post<EncargosGenerados>("/compras/necesidades-venta/generar", { criterio, encargos: encargos.map(({ n, e }) => ({ productoId: n.productoId, proveedorId: e.proveedorId, cantidad: e.cantidad })) })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    setGenerando(false);
    if (!r) return;
    setErrores(r.errores ?? []);
    if (r.pedidos.length > 0) toast(`${r.pedidos.length === 1 ? "Pedido en borrador" : `${r.pedidos.length} pedidos en borrador`}: ${r.pedidos.map((p) => p.numeroCompleto).join(", ")}.`, "ok");
    else toast("No se ha creado ningún pedido: lo que faltaba ya está cubierto.", "err");
    cargar();
  }

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Aprovisionamiento</h1>
        <button className="btn" onClick={generar} disabled={pedidos.length === 0 || generando}>{pedidos.length > 1 ? `Crear ${pedidos.length} pedidos` : "Crear pedido"}</button>
      </div>
      <div className="filtro-criterio">
        <label htmlFor="ap_criterio">Proponer</label>
        <select id="ap_criterio" value={criterio} onChange={(e) => setCriterio(e.target.value as Criterio)}>
          {CRITERIOS.map((c) => (<option key={c.valor} value={c.valor}>{c.nombre}</option>))}
        </select>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {errores.length > 0 && (
        <div className="aviso error" role="alert">
          Estos pedidos no se han creado:
          <ul>{errores.map((e) => (<li key={e}>{e}</li>))}</ul>
        </div>
      )}
      {necesidades === null && !error && <p className="vacio-ficha">Cargando…</p>}
      {necesidades && necesidades.length === 0 && <p className="vacio-ficha">No hay nada que comprar: las existencias y lo que está en camino cubren los pedidos de venta y las órdenes de fabricación.</p>}
      {necesidades && necesidades.length > 0 && (
        <>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha tabla-lineas tabla-encargos" aria-label="Lo que falta por comprar">
              <thead>
                <tr>
                  <th aria-label="Encargar" />
                  <th>Artículo</th>
                  <th className="num">Demanda</th>
                  <th className="num">Físico</th>
                  <th className="num">En camino</th>
                  <th className="num">Falta</th>
                  <th>Proveedor</th>
                  <th className="num">Plazo</th>
                  <th className="num">A pedir</th>
                  <th className="num">Precio neto</th>
                  <th className="num">Importe</th>
                </tr>
              </thead>
              <tbody>
                {necesidades.map((n) => (
                  <Fila key={n.productoId} necesidad={n} eleccion={elegido[n.productoId]} marcado={sel.has(n.productoId)} proveedores={proveedores} onAlternar={() => alternar(n.productoId)}
                    onProveedor={(p) => elegirProveedor(n.productoId, p)} onEleccion={(e) => setElegido((prev) => ({ ...prev, [n.productoId]: { ...prev[n.productoId], ...e } }))} />
                ))}
              </tbody>
            </table>
          </div>
          {pedidos.length > 0 && (
            <>
              <h2 className="seccion-ficha">{pedidos.length === 1 ? "Se creará un pedido" : `Se crearán ${pedidos.length} pedidos`}</h2>
              <ul className="resumen-pedidos" aria-label="Pedidos que se crearán">
                {pedidos.map((p) => (
                  <li key={p.id}>
                    <strong>{p.nombre}</strong>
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

function Fila({ necesidad: n, eleccion, marcado, proveedores, onAlternar, onProveedor, onEleccion }: {
  necesidad: Necesidad; eleccion: Eleccion | undefined; marcado: boolean; proveedores: Proveedor[]; onAlternar: () => void; onProveedor: (id: string) => void; onEleccion: (e: Eleccion) => void;
}) {
  const e = encargo(n, eleccion);
  // Otra cantidad puede tener otro precio, y de quien no ha hecho oferta no se sabe hasta preguntarlo.
  const preguntar = e.proveedorId && e.cantidad > 0 && (eleccion?.cantidad !== undefined || (eleccion?.proveedorId && !e.oferta));
  usePropuestaCompra(preguntar ? { productoId: n.productoId, proveedorId: e.proveedorId, cantidad: e.cantidad, unidad: e.unidad, fecha: hoyIso() } : null,
    (p) => p && onEleccion({ precio: p.precioNeto }));
  const otros = proveedores.filter((p) => p.activo !== false && !n.ofertas.some((o) => o.proveedorId === p.id));
  const plazo = e.oferta ? e.oferta.plazoEntregaDias : proveedores.find((p) => p.id === e.proveedorId)?.plazoEntregaDias ?? 0;
  return (
    <tr className={marcado ? undefined : "fila-apagada"}>
      <td><input type="checkbox" disabled={!e.proveedorId} checked={marcado && !!e.proveedorId} onChange={onAlternar} aria-label={`Encargar ${n.descripcion}`} /></td>
      <td data-titulo="Artículo" className="col-articulo"><div><strong>{n.descripcion}</strong>{n.aviso && <span className="dato-menor mal">{n.aviso}</span>}</div></td>
      <td data-titulo="Demanda" className="num">{cantidad(n.demandaVenta)}</td>
      <td data-titulo="Físico" className="num">{cantidad(n.fisico)}</td>
      <td data-titulo="En camino" className="num">{cantidad(n.pendienteRecibir)}</td>
      <td data-titulo="Falta" className="num">{cantidadCon(n.aComprar, n.unidad)}</td>
      <td data-titulo="Proveedor">
        <select aria-label={`Proveedor de ${n.descripcion}`} value={e.proveedorId} onChange={(x) => onProveedor(x.target.value)}>
          {!n.proveedorId && <option value="">Elige proveedor</option>}
          {n.ofertas.map((o) => (<option key={o.proveedorId} value={o.proveedorId}>{o.nombre} · {cantidadCon(o.cantidad, o.unidad)} a {eurLinea(o.precio)}{o.habitual ? " · habitual" : ""}</option>))}
          {otros.length > 0 && (
            <optgroup label="Sin condiciones para este artículo">
              {otros.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
            </optgroup>
          )}
        </select>
      </td>
      <td data-titulo="Plazo" className="num">{plazo ? cantidadCon(plazo, "día") : ""}</td>
      <td data-titulo="A pedir" className="num">
        <div className="cantidad-unidad">
          <input className="num" type="number" step="any" min="0" aria-label={`Cantidad a pedir de ${n.descripcion}`} value={eleccion?.cantidad ?? String(e.cantidad)} onChange={(x) => onEleccion({ cantidad: x.target.value })} />
          <span title={e.factor !== 1 ? `${e.unidad} de ${cantidadCon(e.factor, n.unidad)}` : undefined}>{unidadPara(e.cantidad, e.unidad)}</span>
        </div>
      </td>
      <td data-titulo="Precio neto" className="num"><div>{eurLinea(e.precio)}{(e.oferta?.deFicha ?? true) && <span className="dato-menor">el de la ficha</span>}</div></td>
      <td data-titulo="Importe" className="num">{eur(e.importe)}</td>
    </tr>
  );
}
