import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad, eurPrecio, fecha } from "../lib/format";
import type { FormularioArticulo } from "../lib/articulos";
import type { Opcion } from "../lib/tipos";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { numeroDeTexto } from "../lib/tabla";
import {
  conListaNueva, cuerpoProveedor, enDivisa, filaNueva, minimoPedido, netoPorBase, ORIGENES_PRECIO, precioPara, preciosDelDia, precioVacio, unidadesDe, unidadPedidoDe, unidadPrecioDe,
  type EstadoProveedores, type FilaPrecio, type FilaProveedor,
} from "../lib/proveedoresArticulo";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";

interface Props {
  form: FormularioArticulo;
  estado: EstadoProveedores;
  proveedores: Opcion[];
  soloLectura: boolean;
  onHabitual: (id: string) => void;
}

/** Pestaña «Proveedores» del artículo: el habitual y, de cada uno, cómo se le pide y a qué precio. */
export function ProveedoresArticulo({ form, estado, proveedores, soloLectura, onHabitual }: Props) {
  const [abierta, setAbierta] = useState<FilaProveedor | null>(null);
  const base = form.unidad || "ud";
  const deProveedor = (id: string) => proveedores.find((p) => p.id === id);
  const habitual = form.proveedorHabitualId;
  const filas = [...estado.filas].sort((a, b) => Number(b.proveedorId === habitual) - Number(a.proveedorId === habitual));
  const sinCondiciones = habitual && !estado.cargando && !estado.error && !filas.some((f) => f.proveedorId === habitual) ? deProveedor(habitual) : undefined;

  function aceptar(fila: FilaProveedor) {
    estado.poner(fila);
    if (!habitual && fila.activo) onHabitual(fila.proveedorId);
    setAbierta(null);
  }

  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Proveedor habitual" id="ar_habitual" ancho={3}>
          <SelectorMaestro id="ar_habitual" valor={habitual} opciones={proveedores} onCambio={onHabitual} vacioTexto="Sin proveedor habitual" />
        </Campo>
        {sinCondiciones && (
          <p className="nota-campo nota-lado">
            Sin condiciones propias, se usa el precio de compra de la ficha.{" "}
            {!soloLectura && <button type="button" className="enlace" onClick={() => setAbierta({ ...filaNueva(form), proveedorId: habitual })}>Añadirlas</button>}
          </p>
        )}
      </div>
      <h3 className="seccion-ficha">Condiciones de compra por proveedor</h3>
      {estado.error && <p className="ayuda-error" role="alert">{estado.error}</p>}
      {estado.cargando && <p className="vacio-ficha">Cargando…</p>}
      {!estado.cargando && !estado.error && filas.length === 0 && <p className="vacio-ficha">Sin condiciones de proveedores para este artículo.</p>}
      {filas.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-proveedores" aria-label="Proveedores del artículo">
            <thead>
              <tr>
                <th>Proveedor</th>
                <th>Referencia del cliente</th>
                <th className="num">Precio hoy</th>
                <th>Unidad de compra</th>
                <th className="num">Plazo</th>
                <th>Última compra</th>
                <th aria-label="Acciones" />
              </tr>
            </thead>
            <tbody>
              {filas.map((f) => {
                const proveedor = deProveedor(f.proveedorId);
                const nombre = proveedor?.nombre ?? "Proveedor";
                const unidad = unidadPedidoDe(form, f);
                const minimo = minimoPedido(f);
                const multiplo = numeroDeTexto(f.multiplo) ?? 0;
                const ultima = estado.leida(f.proveedorId)?.ultimaCompra;
                return (
                  <tr key={f.clave} className={f.activo ? undefined : "fila-apagada"}>
                    <td data-titulo="Proveedor">
                      <div>
                        <button type="button" className="enlace" onClick={() => setAbierta(f)}>{nombre}</button>
                        {f.proveedorId === habitual && <span className="pill ok">Habitual</span>}
                        {proveedor?.activo === false ? <span className="pill err">De baja</span> : !f.activo && <span className="pill">Sin compras</span>}
                      </div>
                    </td>
                    <td data-titulo="Referencia del cliente" className="mono">{f.referenciaProveedor}</td>
                    <td data-titulo="Precio hoy" className="num"><div><PrecioHoy form={form} fila={f} leida={estado.leida(f.proveedorId)} base={base} /></div></td>
                    <td data-titulo="Unidad de compra">
                      <div>
                        {unidadPara(2, unidad)}
                        {minimo > 0 && <span className="dato-menor">mínimo {cantidadCon(minimo, unidad)}</span>}
                        {multiplo > 0 && multiplo !== 1 && <span className="dato-menor">de {cantidad(multiplo)} en {cantidad(multiplo)}</span>}
                      </div>
                    </td>
                    <td data-titulo="Plazo" className="num">{f.plazoEntregaDias ? cantidadCon(numeroDeTexto(f.plazoEntregaDias) ?? 0, "día") : ""}</td>
                    <td data-titulo="Última compra">
                      {ultima && (
                        <div>
                          <span title={ultima.documento ?? undefined}>{fecha(ultima.fecha)}</span>
                          <span className="dato-menor">{cantidadCon(ultima.cantidad, base)} a {eurPrecio(ultima.precio)}</span>
                        </div>
                      )}
                    </td>
                    <td className="acciones-fila">
                      <button type="button" className="btn small secondary" aria-label={`${soloLectura ? "Ver" : "Editar"} las condiciones de ${nombre}`} onClick={() => setAbierta(f)}>{soloLectura ? "Ver" : "Editar"}</button>
                      {!soloLectura && <button type="button" className="btn small ghost" aria-label={`Quitar a ${nombre}`} onClick={() => estado.quitar(f.clave)}>Quitar</button>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {!soloLectura && !estado.cargando && !estado.error && (
        <div className="pie-lista">
          <button type="button" className="btn small secondary" onClick={() => setAbierta(filaNueva(form))}>+ Añadir proveedor</button>
        </div>
      )}
      {abierta && (
        <CondicionesProveedor key={abierta.clave} form={form} fila={abierta} nueva={!estado.filas.some((f) => f.clave === abierta.clave)} soloLectura={soloLectura}
          proveedores={proveedores} usados={estado.filas.filter((f) => f.clave !== abierta.clave).map((f) => f.proveedorId)} onAceptar={aceptar} onCerrar={() => setAbierta(null)} />
      )}
    </>
  );
}

/** Lo que cuesta hoy una unidad base pidiéndole lo mínimo y, si cobra en otra divisa, en euros. */
function PrecioHoy({ form, fila, leida, base }: { form: FormularioArticulo; fila: FilaProveedor; leida: ReturnType<EstadoProveedores["leida"]>; base: string }) {
  const hoy = hoyIso();
  const neto = netoPorBase(form, fila, precioPara(fila.precios, hoy, minimoPedido(fila)));
  if (neto === null) {
    const proximo = fila.precios.filter((p) => p.desde > hoy).map((p) => p.desde).sort()[0];
    return <>Sin precio{proximo && <span className="dato-menor">desde {fecha(proximo)}</span>}</>;
  }
  const enEuros = fila.divisa !== "EUR" && leida?.divisa === fila.divisa && leida.precioCompra === neto ? leida.precioCompraEuros : undefined;
  const tramos = preciosDelDia(fila.precios, hoy).length;
  return (
    <>
      <strong>{enDivisa(neto, fila.divisa)}</strong>/{base}
      {enEuros !== undefined && <span className="dato-menor">{enEuros === null ? "sin tipo de cambio" : enDivisa(enEuros, "EUR")}</span>}
      {tramos > 1 && <span className="dato-menor">{tramos} precios por cantidad</span>}
    </>
  );
}

/** Las condiciones de un proveedor para este artículo. «Aceptar» las deja en la ficha, que las guarda con lo demás. */
function CondicionesProveedor({ form, fila, nueva, soloLectura, proveedores, usados, onAceptar, onCerrar }: {
  form: FormularioArticulo;
  fila: FilaProveedor;
  nueva: boolean;
  soloLectura: boolean;
  proveedores: Opcion[];
  usados: string[];
  onAceptar: (fila: FilaProveedor) => void;
  onCerrar: () => void;
}) {
  const [f, setF] = useState(fila);
  const [divisas, setDivisas] = useState<{ codigo: string; nombre: string }[]>([]);
  // Los que ya no valen se quedan fuera de la vista; cuáles son se decide al abrir, para que ninguno desaparezca al cambiar una fecha.
  const [anteriores] = useState(() => {
    const hoy = hoyIso();
    const vale = preciosDelDia(fila.precios, hoy)[0]?.desde ?? hoy;
    return new Set(fila.precios.filter((p) => p.desde < vale || (p.hasta && p.hasta < hoy)).map((p) => p.clave));
  });
  const [conAnteriores, setConAnteriores] = useState(false);
  useEffect(() => {
    api.get<{ codigo: string; nombre: string }[]>("/divisas").then((l) => setDivisas(Array.isArray(l) ? l : [])).catch(() => setDivisas([]));
  }, []);

  const set = (cambio: Partial<FilaProveedor>) => setF((x) => ({ ...x, ...cambio }));
  const setPrecio = (clave: string, cambio: Partial<FilaPrecio>) => setF((x) => ({ ...x, precios: x.precios.map((p) => (p.clave === clave ? { ...p, ...cambio, origen: "Manual", documento: null } : p)) }));
  const nombre = proveedores.find((p) => p.id === f.proveedorId)?.nombre;
  const base = form.unidad || "ud";
  const pedido = unidadPedidoDe(form, f);
  const hoy = hoyIso();
  const vigentes = preciosDelDia(f.precios, hoy);
  const visibles = f.precios.filter((p) => conAnteriores || !anteriores.has(p.clave));
  const unidades = (actual: string) => [...new Set([...unidadesDe(form), actual])];

  function aceptar() {
    if (!f.proveedorId) throw new Error("Selecciona el proveedor.");
    const { precios } = cuerpoProveedor(form, f);
    const tramos = precios.map((p) => `${p.desde}/${p.cantidadDesde}`);
    if (new Set(tramos).size !== tramos.length) throw new Error("Dos precios empiezan el mismo día para la misma cantidad. Elimina uno.");
    onAceptar(f);
  }

  return (
    <Modal titulo={nombre && !nueva ? nombre : "Proveedor del artículo"} ancho={1040} textoGuardar="Aceptar" onGuardar={soloLectura ? undefined : aceptar} onCerrar={onCerrar}>
      <fieldset className="sin-marco" disabled={soloLectura}>
        <div className="rejilla">
          {nueva && (
            <Campo etiqueta="Proveedor" id="pa_proveedor" ancho={6}>
              <SelectorMaestro id="pa_proveedor" valor={f.proveedorId} opciones={proveedores.filter((p) => !usados.includes(p.id))} onCambio={(proveedorId) => set({ proveedorId })} vacioTexto="Selecciona proveedor" />
            </Campo>
          )}
          <Campo etiqueta="Referencia del cliente" id="pa_referencia">
            <input id="pa_referencia" className="mono" maxLength={60} value={f.referenciaProveedor} onChange={(e) => set({ referenciaProveedor: e.target.value })} />
          </Campo>
          <Campo etiqueta="Descripción del proveedor" id="pa_descripcion" ancho={4}>
            <input id="pa_descripcion" maxLength={200} value={f.descripcionProveedor} onChange={(e) => set({ descripcionProveedor: e.target.value })} />
          </Campo>
          <Campo etiqueta="Unidad de compra" id="pa_unidad">
            <select id="pa_unidad" value={pedido} onChange={(e) => set({ unidadPedido: e.target.value })}>
              {unidades(pedido).map((u) => <option key={u}>{u}</option>)}
            </select>
          </Campo>
          <Campo etiqueta={`Mínimo (${unidadPara(2, pedido)})`} id="pa_minimo" ancho={1}>
            <input id="pa_minimo" className="num" inputMode="decimal" value={f.cantidadMinima} onChange={(e) => set({ cantidadMinima: e.target.value })} />
          </Campo>
          <Campo etiqueta="Múltiplos de" id="pa_multiplo" ancho={1}>
            <input id="pa_multiplo" className="num" inputMode="decimal" value={f.multiplo} onChange={(e) => set({ multiplo: e.target.value })} />
          </Campo>
          <Campo etiqueta="Plazo (días)" id="pa_plazo" ancho={1}>
            <input id="pa_plazo" className="num" inputMode="numeric" value={f.plazoEntregaDias} onChange={(e) => set({ plazoEntregaDias: e.target.value })} />
          </Campo>
          <h3 className="seccion-ficha">Precios</h3>
          <Campo etiqueta="El precio es por" id="pa_por" ancho={1}>
            <input id="pa_por" className="num" inputMode="decimal" value={f.precioPor} onChange={(e) => set({ precioPor: e.target.value })} />
          </Campo>
          <Campo etiqueta="Unidad del precio" id="pa_unidad_precio">
            <select id="pa_unidad_precio" value={unidadPrecioDe(form, f)} onChange={(e) => set({ unidadPrecio: e.target.value })}>
              {unidades(unidadPrecioDe(form, f)).map((u) => <option key={u}>{u}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Divisa" id="pa_divisa">
            <select id="pa_divisa" value={f.divisa} onChange={(e) => set({ divisa: e.target.value })}>
              {!divisas.some((d) => d.codigo === f.divisa) && <option>{f.divisa}</option>}
              {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
            </select>
          </Campo>
        </div>
        {visibles.length === 0 ? (
          <p className="vacio-ficha">Sin precios.</p>
        ) : (
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-precios-proveedor" aria-label="Precios del proveedor">
              <thead>
                <tr>
                  <th>Desde</th>
                  <th>Hasta</th>
                  <th className="num">A partir de ({unidadPara(2, pedido)})</th>
                  <th className="num">Precio</th>
                  <th className="num">Dto. %</th>
                  <th className="num">2.º dto. %</th>
                  <th className="num">Neto por {base}</th>
                  <th>Vigencia</th>
                  <th className="num">PVP recomendado</th>
                  <th>Origen</th>
                  {!soloLectura && <th aria-label="Acciones" />}
                </tr>
              </thead>
              <tbody>
                {visibles.map((p, i) => {
                  const neto = netoPorBase(form, f, p);
                  const n = i + 1;
                  return (
                    <tr key={p.clave} className={anteriores.has(p.clave) ? "fila-apagada" : undefined}>
                      <td data-titulo="Desde"><input type="date" aria-label={`Desde, precio ${n}`} value={p.desde} onChange={(e) => setPrecio(p.clave, { desde: e.target.value })} /></td>
                      <td data-titulo="Hasta"><input type="date" aria-label={`Hasta, precio ${n}`} value={p.hasta} onChange={(e) => setPrecio(p.clave, { hasta: e.target.value })} /></td>
                      <td data-titulo="A partir de"><input className="num" inputMode="decimal" aria-label={`A partir de, precio ${n}`} value={p.cantidadDesde} onChange={(e) => setPrecio(p.clave, { cantidadDesde: e.target.value })} /></td>
                      <td data-titulo="Precio"><input className="num" inputMode="decimal" aria-label={`Precio ${n}`} value={p.precio} onChange={(e) => setPrecio(p.clave, { precio: e.target.value })} /></td>
                      <td data-titulo="Dto. %"><input className="num" inputMode="decimal" aria-label={`Descuento, precio ${n}`} value={p.descuento} onChange={(e) => setPrecio(p.clave, { descuento: e.target.value })} /></td>
                      <td data-titulo="2.º dto. %"><input className="num" inputMode="decimal" aria-label={`Segundo descuento, precio ${n}`} value={p.descuento2} onChange={(e) => setPrecio(p.clave, { descuento2: e.target.value })} /></td>
                      <td data-titulo={`Neto por ${base}`} className="num">{neto === null ? "" : enDivisa(neto, f.divisa)}</td>
                      <td data-titulo="Vigencia" className="col-vale">
                        {vigentes.some((v) => v.clave === p.clave) ? <span className="pill ok">Hoy</span> : p.desde > hoy ? <span className="pill info">Próximo</span> : "Vencido"}
                      </td>
                      <td data-titulo="PVP recomendado"><input className="num" inputMode="decimal" aria-label={`PVP recomendado, precio ${n}`} value={p.pvpRecomendado} onChange={(e) => setPrecio(p.clave, { pvpRecomendado: e.target.value })} /></td>
                      <td data-titulo="Origen">{[ORIGENES_PRECIO[p.origen], p.documento].filter(Boolean).join(" ")}</td>
                      {!soloLectura && (
                        <td className="acciones-fila">
                          <button type="button" className="btn small ghost" aria-label={`Quitar el precio ${n}`} onClick={() => set({ precios: f.precios.filter((x) => x.clave !== p.clave) })}>Quitar</button>
                        </td>
                      )}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </fieldset>
      <div className="pie-lista">
        {!soloLectura && (
          <>
            {vigentes.length > 0 && vigentes[0].desde < hoy && (
              <button type="button" className="btn small secondary" onClick={() => set({ precios: conListaNueva(f.precios, hoy) })}>Cambiar precios desde hoy</button>
            )}
            <button type="button" className="btn small secondary" onClick={() => set({ precios: [...f.precios, precioVacio(vigentes[0]?.desde ?? hoy)] })}>+ Añadir precio</button>
          </>
        )}
        {anteriores.size > 0 && (
          <button type="button" className="enlace" onClick={() => setConAnteriores((v) => !v)}>
            {conAnteriores ? "Ocultar los precios anteriores" : anteriores.size === 1 ? "Ver 1 precio anterior" : `Ver ${anteriores.size} precios anteriores`}
          </button>
        )}
      </div>
      <fieldset className="sin-marco" disabled={soloLectura}>
        <div className="rejilla">
          <Campo etiqueta="Observaciones" id="pa_observaciones" ancho={6}>
            <textarea id="pa_observaciones" rows={2} maxLength={1000} value={f.observaciones} onChange={(e) => set({ observaciones: e.target.value })} />
          </Campo>
        </div>
        <label className="casilla">
          <input type="checkbox" checked={f.activo} onChange={(e) => set({ activo: e.target.checked })} />
          Disponible para compra
        </label>
      </fieldset>
    </Modal>
  );
}
