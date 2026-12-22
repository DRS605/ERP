import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad, eurPrecio } from "../lib/format";
import { numeroDeTexto } from "../lib/tabla";
import type { Articulo } from "../lib/articulos";
import { claveVariante, combinaciones, iguales, separarValores, type Caracteristica, type Eje } from "../lib/caracteristicas";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";

const MAXIMO = 200;

interface Props {
  articulo: Articulo;
  padre: Articulo | null;
  variantes: Articulo[] | null;
  puedeEditar: boolean;
  onAbrirArticulo?: (id: string) => void;
  onCreadas: (nuevas: Articulo[]) => void;
}

const enTexto = (n: number | null | undefined) => (n ? String(n).replace(".", ",") : "");

/**
 * Las variantes de un artículo, una columna por característica, y las que faltan: se eligen los valores de cada una (tallas y
 * colores) y se crean todas las combinaciones de una vez. En una variante, de qué artículo sale.
 */
export function VariantesArticulo({ articulo, padre, variantes, puedeEditar, onAbrirArticulo, onCreadas }: Props) {
  const [maestro, setMaestro] = useState<Caracteristica[] | null>(null);
  /** Los elegidos; null mientras valgan los de las variantes que ya hay. */
  const [elegidos, setElegidos] = useState<Eje[] | null>(null);
  const [codigo, setCodigo] = useState("");
  const [venta, setVenta] = useState(enTexto(articulo.precioUnitario));
  const [compra, setCompra] = useState(enTexto(articulo.precioCompra));
  const [nueva, setNueva] = useState(false);
  const [error, setError] = useState("");
  const [aviso, setAviso] = useState("");
  const [ocupado, setOcupado] = useState(false);

  useEffect(() => {
    api.get<Caracteristica[]>("/caracteristicas").then((l) => setMaestro(Array.isArray(l) ? l : [])).catch((e: Error) => { setMaestro([]); setError(e.message); });
  }, []);

  // Las características por las que ya se distinguen, en su orden.
  const actuales = useMemo(() => {
    const ejes: { id: string | null; nombre: string }[] = [];
    for (const a of (variantes ?? []).flatMap((v) => v.atributos ?? [])) {
      if (!ejes.some((e) => (e.id && a.caracteristicaId ? e.id === a.caracteristicaId : iguales(e.nombre, a.nombre)))) ejes.push({ id: a.caracteristicaId, nombre: a.nombre });
    }
    return ejes;
  }, [variantes]);
  const ejes = elegidos ?? actuales.filter((e) => e.id).map((e) => ({ id: e.id as string, valores: [] }));

  if (articulo.productoPadreId) {
    return (
      <p className="vacio-ficha">
        Es la variante «{articulo.variante}» de{" "}
        {padre ? (onAbrirArticulo ? <button type="button" className="enlace" onClick={() => onAbrirArticulo(padre.id)}>{padre.referencia} {padre.nombre}</button> : `${padre.referencia} ${padre.nombre}`) : "otro artículo"}.
      </p>
    );
  }

  const listas = (maestro ?? []).filter((c) => c.tipo === "Lista");
  const existentes = new Set((variantes ?? []).map((v) => claveVariante((v.atributos ?? []).map((a) => ({ id: a.caracteristicaId, valor: a.valor })))));
  const todas = combinaciones(ejes);
  const porCrear = todas.filter((c) => !existentes.has(claveVariante(c.map((valor, i) => ({ id: ejes[i].id, valor })))));
  const yaEstan = todas.length - porCrear.length;

  const cambiarEje = (id: string, valores: string[]) => setElegidos(ejes.map((e) => (e.id === id ? { ...e, valores } : e)));
  function precio(texto: string, que: string) {
    if (!texto.trim()) return null;
    const n = numeroDeTexto(texto);
    if (n === null || n < 0) throw new Error(`El precio de ${que} no es un número.`);
    return n;
  }

  async function crear() {
    setOcupado(true);
    setError("");
    setAviso("");
    try {
      const precios = { precioUnitario: precio(venta, "venta"), precioCompra: precio(compra, "compra") };
      let creadas: Articulo[];
      if (porCrear.length === 1 && codigo.trim()) {
        const atributos = porCrear[0].map((valor, i) => ({ caracteristicaId: ejes[i].id, valor }));
        creadas = [await api.post<Articulo>(`/productos/${articulo.id}/variantes`, { atributos, referencia: codigo.trim(), ...precios })];
      } else {
        creadas = (await api.post<{ creadas: Articulo[] }>(`/productos/${articulo.id}/variantes/combinar`, {
          ejes: ejes.map((e) => ({ caracteristicaId: e.id, valores: e.valores })), ...precios,
        })).creadas;
      }
      onCreadas(creadas);
      setElegidos(ejes.map((e) => ({ ...e, valores: [] })));
      setCodigo("");
      setAviso(creadas.length === 1 ? `Variante ${creadas[0].referencia} creada.` : `${creadas.length} variantes creadas.`);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudieron crear las variantes.");
    } finally {
      setOcupado(false);
    }
  }

  return (
    <>
      {variantes === null ? <p className="vacio-ficha">Cargando…</p> : variantes.length === 0 ? <p className="vacio-ficha">Sin variantes.</p> : (
        <table className="tabla-ficha" aria-label="Variantes">
          <thead>
            <tr><th>Código</th>{actuales.map((e) => <th key={e.nombre}>{e.nombre}</th>)}<th className="num">Compra</th><th className="num">Venta</th><th className="num">Stock</th></tr>
          </thead>
          <tbody>
            {variantes.map((v) => (
              <tr key={v.id}>
                <td data-titulo="Código">
                  <span className="mono">{onAbrirArticulo ? <button type="button" className="enlace" onClick={() => onAbrirArticulo(v.id)}>{v.referencia}</button> : v.referencia}</span>
                  {!v.activo && <span className="pill err marca-baja">De baja</span>}
                </td>
                {actuales.map((e) => (
                  <td key={e.nombre} data-titulo={e.nombre}>{(v.atributos ?? []).find((a) => (e.id && a.caracteristicaId ? a.caracteristicaId === e.id : iguales(a.nombre, e.nombre)))?.valor ?? ""}</td>
                ))}
                <td className="num" data-titulo="Compra">{v.precioCompra ? eurPrecio(v.precioCompra) : "—"}</td>
                <td className="num" data-titulo="Venta">{eurPrecio(v.precioUnitario)}</td>
                <td className="num" data-titulo="Stock">{v.controlarStock ? cantidad(v.stock) : "—"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      {puedeEditar && articulo.activo && maestro && (
        <>
          <h3 className="seccion-ficha">Variantes nuevas</h3>
          {ejes.map((e) => {
            const c = listas.find((x) => x.id === e.id);
            return c && (
              <EjeVariantes key={e.id} caracteristica={c} elegidos={e.valores} onCambio={(valores) => cambiarEje(e.id, valores)}
                onQuitar={() => setElegidos(ejes.filter((x) => x.id !== e.id))} />
            );
          })}
          <div className="acciones-lista acciones-pestana">
            <SelectorMaestro id="ar_var_eje" etiqueta="Característica que las distingue" valor="" vacioTexto={ejes.length === 0 ? "Se distinguen por…" : "Y también por…"}
              opciones={listas.filter((c) => c.activa && !ejes.some((e) => e.id === c.id)).map((c) => ({ id: c.id, nombre: c.nombre }))}
              onCambio={(v) => v && setElegidos([...ejes, { id: v, valores: [] }])} />
            <button type="button" className="btn small ghost" onClick={() => setNueva(true)}>+ Nueva característica</button>
          </div>
          {porCrear.length > 0 && (
            <div className="rejilla">
              <Campo etiqueta="Precio de venta" id="ar_var_venta" ancho={1}>
                <input id="ar_var_venta" className="num" inputMode="decimal" value={venta} onChange={(e) => setVenta(e.target.value)} />
              </Campo>
              <Campo etiqueta="Precio de compra" id="ar_var_compra" ancho={1}>
                <input id="ar_var_compra" className="num" inputMode="decimal" value={compra} onChange={(e) => setCompra(e.target.value)} />
              </Campo>
              {porCrear.length === 1 && (
                <Campo etiqueta="Código" id="ar_var_codigo">
                  <input id="ar_var_codigo" className="mono" maxLength={40} value={codigo} onChange={(e) => setCodigo(e.target.value)} />
                </Campo>
              )}
              <p className="nota-campo nota-fila">{porCrear.length === 1 ? `Sin código, toma el siguiente de ${articulo.referencia}-0001.` : `Los códigos siguen la numeración de ${articulo.referencia}-0001.`}</p>
            </div>
          )}
          {yaEstan > 0 && <p className="nota-campo">{yaEstan === 1 ? "Una de las combinaciones ya existe" : `${yaEstan} de las combinaciones ya existen`} y no cambia{yaEstan === 1 ? "" : "n"}.</p>}
          {porCrear.length > MAXIMO && <p className="ayuda-error" role="alert">Son {porCrear.length} combinaciones: como mucho se crean {MAXIMO} de una vez.</p>}
          {error && <p className="ayuda-error" role="alert">{error}</p>}
          <div className="pie-lista">
            <button type="button" className="btn small secondary" disabled={ocupado || porCrear.length === 0 || porCrear.length > MAXIMO} onClick={crear}>
              {ocupado ? "Creando…" : porCrear.length > 1 ? `Crear ${porCrear.length} variantes` : "Crear variante"}
            </button>
          </div>
        </>
      )}
      {nueva && (
        <NuevaCaracteristica onCerrar={() => setNueva(false)}
          onCreada={(c) => {
            setMaestro((l) => [...(l ?? []), c]);
            setElegidos([...ejes, { id: c.id, valores: [...c.valores] }]);
            setNueva(false);
          }} />
      )}
    </>
  );
}

/** Los valores de una característica para marcar los que se combinan. */
function EjeVariantes({ caracteristica: c, elegidos, onCambio, onQuitar }: { caracteristica: Caracteristica; elegidos: string[]; onCambio: (v: string[]) => void; onQuitar: () => void }) {
  const [otro, setOtro] = useState("");
  // En el orden de la lista; los que se añaden aquí, al final.
  const valores = [...c.valores, ...elegidos.filter((v) => !c.valores.some((x) => iguales(x, v)))];
  const alternar = (v: string) => onCambio(valores.filter((x) => (x === v ? !elegidos.includes(v) : elegidos.includes(x))));
  function anadir() {
    const v = otro.trim();
    const suyo = valores.find((x) => iguales(x, v));
    if (v && !(suyo && elegidos.includes(suyo))) onCambio([...elegidos, suyo ?? v]);
    setOtro("");
  }
  return (
    <div className="eje-variantes" role="group" aria-label={c.nombre}>
      <div className="eje-cabecera">
        <strong>{c.nombre}</strong>
        {valores.length > 1 && (
          <button type="button" className="enlace" onClick={() => onCambio(elegidos.length === valores.length ? [] : valores)}>{elegidos.length === valores.length ? "Ninguno" : "Todos"}</button>
        )}
        <button type="button" className="enlace" aria-label={`Quitar ${c.nombre}`} onClick={onQuitar}>Quitar</button>
      </div>
      <div className="opciones-eje">
        {valores.map((v) => (
          <label key={v} className="casilla">
            <input type="checkbox" checked={elegidos.includes(v)} onChange={() => alternar(v)} />
            {v}
          </label>
        ))}
        {c.admiteValoresNuevos && (
          <span className="valor-nuevo">
            <input aria-label={`Otro valor de ${c.nombre}`} maxLength={80} value={otro} onChange={(e) => setOtro(e.target.value)}
              onKeyDown={(e) => { if (e.key === "Enter") { e.preventDefault(); anadir(); } }} />
            <button type="button" className="btn small ghost" disabled={!otro.trim()} onClick={anadir}>Añadir</button>
          </span>
        )}
        {valores.length === 0 && !c.admiteValoresNuevos && <span className="nota-campo">No tiene valores: se ponen en su ficha.</span>}
      </div>
    </div>
  );
}

/** Alta rápida de una característica de lista con sus valores, sin salir del artículo. */
function NuevaCaracteristica({ onCerrar, onCreada }: { onCerrar: () => void; onCreada: (c: Caracteristica) => void }) {
  const [nombre, setNombre] = useState("");
  const [valores, setValores] = useState("");
  async function guardar() {
    if (!nombre.trim()) throw new Error("Escribe el nombre de la característica.");
    onCreada(await api.post<Caracteristica>("/caracteristicas", { nombre: nombre.trim(), valores: separarValores(valores), admiteValoresNuevos: true }));
  }
  return (
    <Modal titulo="Nueva característica" onCerrar={onCerrar} onGuardar={guardar} textoGuardar="Crear">
      <label htmlFor="nc_nombre">Nombre</label>
      <input id="nc_nombre" maxLength={60} value={nombre} onChange={(e) => setNombre(e.target.value)} />
      <label htmlFor="nc_valores">Valores, uno por línea o separados por comas</label>
      <textarea id="nc_valores" rows={3} value={valores} onChange={(e) => setValores(e.target.value)} />
    </Modal>
  );
}
