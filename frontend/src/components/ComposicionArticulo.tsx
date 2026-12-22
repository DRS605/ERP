import { useEffect, useMemo, useState, type Dispatch, type SetStateAction } from "react";
import { api } from "../lib/cliente";
import { cantidad, eurPrecio } from "../lib/format";
import { margen, type Articulo, type FormularioArticulo } from "../lib/articulos";
import {
  cambiaComposicion, cifrasComposicion, costeCalculado, esKit, filaComponente, importeComponente, moverFila, precioCalculado, TIPOS_COMPOSICION,
  type Composicion, type CompuestoIgual, type DatosComponente, type FilaComponente, type ReglasComposicion, type TipoComposicion, type UsoComponente,
} from "../lib/composicion";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { numeroDeTexto } from "../lib/tabla";
import type { Opcion } from "../lib/tipos";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  /** El artículo, si ya está dado de alta. */
  articuloId?: string;
  form: FormularioArticulo;
  onForm: Dispatch<SetStateAction<FormularioArticulo>>;
  leida: Composicion | null;
  cargando: boolean;
  fallo: boolean;
  soloLectura: boolean;
  onAbrirArticulo?: (id: string) => void;
}

interface DatosArticulo extends DatosComponente {
  id: string;
  referencia: string;
  nombre: string;
  unidad: string;
  activo?: boolean;
  composicion?: TipoComposicion | null;
  controlarStock?: boolean;
  stock?: number;
}

const enTexto = (n: number) => String(n).replace(".", ",");
const porciento = (n: number) => `${n.toLocaleString("es-ES")} %`;
/** «2 ud de Aceite, 1 ud de Vino». */
const resumen = (c: Composicion["componentes"]) => c.map((x) => `${cantidadCon(x.cantidad, x.unidad)} de ${x.nombre}`).join(", ");

/**
 * Pestaña «Composición»: de qué artículos se compone, en su orden, y qué hace el compuesto con ellos: es un kit que se vende por sus
 * componentes o se fabrica con ellos; de dónde salen su precio y su coste, y si se imprime lo que lleva. Debajo, dónde se usa él.
 */
export function ComposicionArticulo({ articuloId, form, onForm, leida, cargando, fallo, soloLectura, onAbrirArticulo }: Props) {
  const [articulos, setArticulos] = useState<Articulo[] | null>(null);
  const [usos, setUsos] = useState<UsoComponente[]>([]);
  const [iguales, setIguales] = useState<CompuestoIgual[]>([]);
  useEffect(() => {
    api.get<Articulo[]>("/productos").then((l) => setArticulos(Array.isArray(l) ? l : [])).catch(() => setArticulos([]));
  }, []);
  useEffect(() => {
    if (!articuloId) return;
    api.get<UsoComponente[]>(`/productos/${articuloId}/usos`).then((l) => setUsos(Array.isArray(l) ? l : [])).catch(() => setUsos([]));
  }, [articuloId]);

  const { componentes: filas, reglas } = form;
  const kit = reglas.tipo === "Kit";
  const deLeida = useMemo(() => new Map((leida?.componentes ?? []).map((c) => [c.componenteId, c])), [leida]);
  // Los componentes ya guardados que no están en el catálogo activo (de baja) se conservan con los datos leídos.
  const porId = useMemo(() => {
    const m = new Map<string, DatosArticulo>();
    for (const c of deLeida.values()) {
      m.set(c.componenteId, {
        id: c.componenteId, referencia: c.referencia ?? "", nombre: c.nombre, unidad: c.unidad, precioUnitario: c.precioUnitario ?? 0, precioCompra: c.costeUnitario, activo: false,
        composicion: c.composicion, controlarStock: c.stock != null, stock: c.stock ?? undefined,
      });
    }
    for (const a of articulos ?? []) m.set(a.id, { ...a, esServicio: a.tipo === "Servicio" });
    if (articuloId) m.delete(articuloId);
    return m;
  }, [articulos, deLeida, articuloId]);
  const opciones: Opcion[] = useMemo(() => [...porId.values()].map((a) => ({ id: a.id, nombre: a.nombre, codigo: a.referencia || undefined, activo: a.activo })), [porId]);
  const cifras = cifrasComposicion(form, (id) => porId.get(id));

  // El precio y el coste que salen de los componentes se ven al momento en la pestaña de precios; al guardar los calcula la API.
  const listo = articulos !== null && !cargando && !fallo && !soloLectura;
  const [precio, coste] = [precioCalculado(form) ? enTexto(cifras.precio) : form.precioUnitario, costeCalculado(form) ? enTexto(cifras.coste) : form.precioCompra];
  useEffect(() => {
    if (listo && (precio !== form.precioUnitario || coste !== form.precioCompra)) onForm((f) => ({ ...f, precioUnitario: precio, precioCompra: coste }));
  }, [listo, precio, coste, form.precioUnitario, form.precioCompra, onForm]);

  // Aviso, mientras se escribe, de que ya hay otro con la misma lista.
  const firma = JSON.stringify(filas.map((f) => ({ componenteId: f.componenteId, cantidad: numeroDeTexto(f.cantidad) ?? 0 })).filter((f) => f.componenteId));
  useEffect(() => {
    setIguales([]);
    const lista = JSON.parse(firma) as { componenteId: string; cantidad: number }[];
    if (soloLectura || lista.length === 0 || lista.some((c) => c.cantidad <= 0)) return;
    let vigente = true;
    const espera = setTimeout(() => {
      api.post<CompuestoIgual[]>("/productos/composiciones/iguales", lista)
        .then((l) => vigente && setIguales((Array.isArray(l) ? l : []).filter((x) => x.id !== articuloId))).catch(() => undefined);
    }, 400);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [firma, articuloId, soloLectura]);

  if (fallo) return <p className="ayuda-error" role="alert">No se pudo leer la composición: vuelve a abrir la ficha para cambiarla.</p>;
  if (cargando) return <p className="vacio-ficha">Cargando…</p>;

  const setFilas = (componentes: FilaComponente[]) => onForm((f) => ({ ...f, componentes }));
  const setReglas = (cambio: Partial<ReglasComposicion>) => onForm((f) => ({ ...f, reglas: { ...f.reglas, ...cambio } }));
  const cambiar = (clave: string, cambio: Partial<FilaComponente>) => setFilas(filas.map((f) => (f.clave === clave ? { ...f, ...cambio } : f)));
  const empezar = (tipo: TipoComposicion) => onForm((f) => ({ ...f, componentes: [filaComponente()], reglas: { ...f.reglas, tipo, precioSegun: tipo === "Kit", desglosar: tipo === "Kit" } }));
  const sinCambios = !soloLectura && leida?.esCompuesto ? !cambiaConError(leida, form) : !!leida?.esCompuesto;
  const venta = numeroDeTexto(form.precioUnitario);
  const margenCompuesto = margen(venta, cifras.coste);
  const pesoDistinto = cifras.peso && (cifras.peso.neto !== numeroDeTexto(form.pesoNeto) || cifras.peso.bruto !== numeroDeTexto(form.pesoBruto));

  return (
    <>
      {filas.length === 0 ? (
        <>
          <p className="vacio-ficha">Artículo simple. Un kit se vende como uno y saca del almacén sus componentes; lo que se fabrica los gasta al hacerlo y tiene sus propias existencias.</p>
          {!soloLectura && (
            <div className="pie-lista">
              <button type="button" className="btn small secondary" onClick={() => empezar("Kit")}>Componer un kit</button>
              <button type="button" className="btn small secondary" onClick={() => empezar("Fabricacion")}>Componer lo que se fabrica</button>
            </div>
          )}
        </>
      ) : (
        <>
          <div className="rejilla">
            <Campo etiqueta="Tipo" id="ar_ctipo" ancho={3}>
              <select id="ar_ctipo" value={reglas.tipo} onChange={(e) => setReglas({ tipo: e.target.value as TipoComposicion })}>
                {TIPOS_COMPOSICION.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
              </select>
            </Campo>
            <div className="campo ancho-3 campo-casilla">
              {kit ? (
                <label className="casilla" htmlFor="ar_cdesglosar">
                  <input id="ar_cdesglosar" type="checkbox" checked={reglas.desglosar} onChange={(e) => setReglas({ desglosar: e.target.checked })} />
                  Imprimir lo que lleva en los documentos de venta
                </label>
              ) : (
                <label className="casilla" htmlFor="ar_ccoste">
                  <input id="ar_ccoste" type="checkbox" checked={reglas.costeSegun} onChange={(e) => setReglas({ costeSegun: e.target.checked })} />
                  Su precio de compra es lo que cuestan sus componentes
                </label>
              )}
            </div>
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="ar_cprecio">
                <input id="ar_cprecio" type="checkbox" checked={reglas.precioSegun} onChange={(e) => setReglas({ precioSegun: e.target.checked })} />
                Su precio de venta es la suma de los de sus componentes
              </label>
            </div>
            {reglas.precioSegun && (
              <Campo etiqueta="Ajuste del conjunto (%)" id="ar_cajuste">
                <input id="ar_cajuste" className="num" inputMode="decimal" value={reglas.ajuste} onChange={(e) => setReglas({ ajuste: e.target.value })} />
              </Campo>
            )}
          </div>
          {iguales.length > 0 && (
            <p className="aviso" role="note">
              <span>Ya hay {iguales.length === 1 ? "otro artículo" : `otros ${iguales.length} artículos`} con esta misma lista:{" "}
                {iguales.map((x, i) => <span key={x.id}>{i > 0 && ", "}{onAbrirArticulo ? <button type="button" className="enlace" onClick={() => onAbrirArticulo(x.id)}>{x.nombre}</button> : x.nombre}</span>)}.</span>
            </p>
          )}
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-composicion" aria-label="Composición">
              <thead>
                <tr>
                  <th>Componente</th><th className="num">Cantidad</th>{!kit && <th className="num">Merma %</th>}<th className="num">Coste</th><th className="num">Venta</th>
                  {reglas.precioSegun && <th className="num">Ajuste %</th>}<th className="num">Hay</th><th aria-label="Acciones" />
                </tr>
              </thead>
              <tbody>
                {filas.map((f, i) => {
                  const a = porId.get(f.componenteId);
                  const importe = importeComponente(f, a, reglas);
                  const suyos = deLeida.get(f.componenteId)?.componentes;
                  const hay = a?.composicion === "Kit" || a?.controlarStock ? a.stock ?? 0 : null;
                  return (
                    <tr key={f.clave}>
                      <td className="col-texto" data-titulo="Componente">
                        <div>
                          <SelectorMaestro id={`ar_comp_${i}`} etiqueta={`Componente ${i + 1}`} valor={f.componenteId} opciones={opciones} onCambio={(v) => cambiar(f.clave, { componenteId: v })} vacioTexto="Elige artículo" />
                          {suyos && suyos.length > 0 && <span className="dato-menor">Lleva {resumen(suyos)}</span>}
                        </div>
                      </td>
                      <td data-titulo="Cantidad" className="num">
                        <div className="cantidad-componente">
                          <input aria-label={`Cantidad del componente ${i + 1}`} className="num" inputMode="decimal" size={7} value={f.cantidad} onChange={(e) => cambiar(f.clave, { cantidad: e.target.value })} />
                          <span>{a ? unidadPara(importe.cantidad, a.unidad) : ""}</span>
                        </div>
                      </td>
                      {!kit && (
                        <td data-titulo="Merma %" className="num">
                          <input aria-label={`Merma del componente ${i + 1}`} className="num" inputMode="decimal" size={4} value={f.merma} onChange={(e) => cambiar(f.clave, { merma: e.target.value })} />
                        </td>
                      )}
                      <td data-titulo="Coste" className="num"><div>{a ? eurPrecio(importe.coste) : ""}{a && importe.cantidad !== 1 && <span className="dato-menor">{eurPrecio(a.precioCompra)} por {a.unidad}</span>}</div></td>
                      <td data-titulo="Venta" className="num"><div>{a ? eurPrecio(importe.venta) : ""}{a && importe.cantidad !== 1 && <span className="dato-menor">{eurPrecio(a.precioUnitario)} por {a.unidad}</span>}</div></td>
                      {reglas.precioSegun && (
                        <td data-titulo="Ajuste %" className="num">
                          <input aria-label={`Ajuste del precio del componente ${i + 1}`} className="num" inputMode="decimal" size={4} value={f.ajuste} onChange={(e) => cambiar(f.clave, { ajuste: e.target.value })} />
                        </td>
                      )}
                      <td data-titulo="Hay" className="num">{hay === null ? "" : cantidad(hay)}</td>
                      <td className="acciones-fila">
                        {!soloLectura && filas.length > 1 && (
                          <>
                            <button type="button" className="btn small ghost" aria-label={`Subir el componente ${i + 1}`} disabled={i === 0} onClick={() => setFilas(moverFila(filas, i, i - 1))}>↑</button>
                            <button type="button" className="btn small ghost" aria-label={`Bajar el componente ${i + 1}`} disabled={i === filas.length - 1} onClick={() => setFilas(moverFila(filas, i, i + 1))}>↓</button>
                          </>
                        )}
                        {onAbrirArticulo && a && <button type="button" className="btn small ghost" aria-label={`Abrir el componente ${i + 1}`} onClick={() => onAbrirArticulo(a.id)}>Abrir</button>}
                        {!soloLectura && <button type="button" className="btn small ghost" aria-label={`Quitar el componente ${i + 1}`} onClick={() => setFilas(filas.filter((x) => x.clave !== f.clave))}>Quitar</button>}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
          {!soloLectura && (
            <div className="pie-lista">
              <button type="button" className="btn small secondary" onClick={() => setFilas([...filas, filaComponente()])}>+ Añadir componente</button>
              {!costeCalculado(form) && cifras.coste > 0 && cifras.coste !== numeroDeTexto(form.precioCompra) && (
                <button type="button" className="btn small ghost" onClick={() => onForm((f) => ({ ...f, precioCompra: enTexto(cifras.coste) }))}>Usar {eurPrecio(cifras.coste)} como precio de compra</button>
              )}
              {pesoDistinto && cifras.peso && (
                <button type="button" className="btn small ghost" onClick={() => onForm((f) => ({ ...f, pesoNeto: enTexto(cifras.peso!.neto), pesoBruto: enTexto(cifras.peso!.bruto) }))}>
                  Usar {cantidad(cifras.peso.bruto)} kg como su peso
                </button>
              )}
            </div>
          )}
          <div className="cifras-riesgo" aria-label="Cifras del compuesto">
            <div className="cifra-riesgo">
              <span className="cifra-titulo">Cuesta</span>
              <span className="cifra-valor">{eurPrecio(cifras.coste)}</span>
              <span className="cifra-detalle">{kit ? "la suma de sus componentes" : "sus componentes, con su merma"}</span>
            </div>
            <div className="cifra-riesgo">
              <span className="cifra-titulo">Se vende a</span>
              <span className="cifra-valor">{venta === null ? "—" : eurPrecio(venta)}</span>
              <span className="cifra-detalle">{cifras.venta > 0 && venta !== cifras.venta ? `sus componentes suman ${eurPrecio(cifras.venta)}` : cifras.venta > 0 ? "lo que suman sus componentes" : "sus componentes no tienen precio de venta"}</span>
            </div>
            <div className="cifra-riesgo">
              <span className="cifra-titulo">Margen sobre venta</span>
              <span className={`cifra-valor${margenCompuesto !== null && margenCompuesto < 0 ? " neg" : ""}`}>{margenCompuesto === null ? "—" : porciento(margenCompuesto)}</span>
              <span className="cifra-detalle">{venta ? eurPrecio(venta - cifras.coste) : "Sin precio de venta"}</span>
            </div>
            <div className="cifra-riesgo">
              <span className="cifra-titulo">{kit ? "Se pueden servir" : "Se pueden hacer"}</span>
              <span className="cifra-valor">{sinCambios && leida?.disponible != null ? cantidad(leida.disponible) : "—"}</span>
              <span className="cifra-detalle">{!sinCambios ? "Se sabrá al guardar" : leida?.disponible == null ? "Ningún componente lleva existencias" : "con lo que hay de sus componentes"}</span>
            </div>
          </div>
          {sinCambios && (leida?.niveles ?? 0) > 1 && leida?.materiales && (
            <>
              <h3 className="seccion-ficha">Materiales en total, por unidad</h3>
              <div className="tabla-desplazable">
                <table className="tabla-ficha" aria-label="Materiales">
                  <thead><tr><th>Código</th><th>Material</th><th className="num">Cantidad</th><th className="num">Hay</th></tr></thead>
                  <tbody>
                    {leida.materiales.map((m) => (
                      <tr key={m.productoId}>
                        <td data-titulo="Código" className="mono">{m.referencia}</td><td data-titulo="Material">{m.nombre}</td>
                        <td data-titulo="Cantidad" className="num">{cantidadCon(m.cantidad, m.unidad)}</td><td data-titulo="Hay" className="num">{m.stock === null ? "" : cantidad(m.stock)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </>
      )}
      {usos.length > 0 && (
        <>
          <h3 className="seccion-ficha">Forma parte de</h3>
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Forma parte de">
              <thead><tr><th>Código</th><th>Artículo</th><th>Tipo</th><th className="num">Lleva de este</th><th aria-label="Acciones" /></tr></thead>
              <tbody>
                {usos.map((u) => (
                  <tr key={u.productoId} className={u.activo ? undefined : "fila-apagada"}>
                    <td data-titulo="Código" className="mono">{u.referencia}</td>
                    <td data-titulo="Artículo"><div>{u.nombre}{u.nivel > 1 && <span className="dato-menor">dentro de otro de sus componentes</span>}{!u.activo && <span className="pill err">De baja</span>}</div></td>
                    <td data-titulo="Tipo">{u.tipo === "Kit" ? "Kit" : "Se fabrica"}</td>
                    <td data-titulo="Lleva de este" className="num">{cantidadCon(u.cantidad, form.unidad || "ud")}</td>
                    <td className="acciones-fila">{onAbrirArticulo && <button type="button" className="btn small ghost" aria-label={`Abrir ${u.nombre}`} onClick={() => onAbrirArticulo(u.productoId)}>Abrir</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </>
  );
}

/** Con algo a medio escribir también hay cambios. */
function cambiaConError(leida: Composicion, form: FormularioArticulo): boolean {
  try {
    return cambiaComposicion(leida, form);
  } catch {
    return true;
  }
}

/** Lo que ve la pestaña de almacén de un kit: no tiene existencias propias. */
export function AvisoKit({ form, leida }: { form: FormularioArticulo; leida: Composicion | null }) {
  if (!esKit(form)) return null;
  return (
    <p className="vacio-ficha">
      Un kit no tiene existencias propias: al venderlo salen del almacén las de sus componentes.
      {leida?.disponible != null && ` Con lo que hay se pueden servir ${cantidad(leida.disponible)}.`}
    </p>
  );
}
