import { useCallback, useEffect, useMemo, useState } from "react";
import { ApiError } from "../lib/api";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import {
  cuerpoCaracteristica, ErrorCaracteristica, filaValor, formularioCaracteristicaDe, formularioCaracteristicaVacio, iguales, nombreTipo, planValores, separarValores,
  seUneCon, TIPOS_CARACTERISTICA,
  type ArticuloConCaracteristica, type Caracteristica, type FilaValor, type FormularioCaracteristica, type TipoCaracteristica, type UsoCaracteristica,
} from "../lib/caracteristicas";

interface Props {
  /** La característica a editar; null para darla de alta. */
  caracteristica: Caracteristica | null;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la característica como quedó y el mensaje para el usuario. */
  onGuardado: (caracteristica: Caracteristica | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta: hay que refrescar la lista. */
  onCambio: () => void;
  onAbrirArticulo?: (id: string) => void;
  onAbrirFamilia?: (id: string) => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

const enArticulos = (n: number) => (n === 1 ? "1 artículo" : `${n} artículos`);

/**
 * Ficha de una característica: su tipo de dato y lo que admite, los valores de su lista (con cuántos artículos tiene cada
 * uno; cambiarle el nombre lo cambia en ellos), las familias que la llevan y los artículos con el valor que tienen hoy.
 */
export function FichaCaracteristica({ caracteristica, onCerrar, onGuardado, onCambio, onAbrirArticulo, onAbrirFamilia, pestana }: Props) {
  const [editando, setEditando] = useState<Caracteristica | null>(caracteristica);
  const [form, setForm] = useState<FormularioCaracteristica>(() => (caracteristica ? formularioCaracteristicaDe(caracteristica) : formularioCaracteristicaVacio()));
  const [uso, setUso] = useState<UsoCaracteristica | null>(null);
  const [errorUso, setErrorUso] = useState("");
  const [dialogo, setDialogo] = useState<"baja" | "eliminar" | { enUso: string } | null>(null);
  const puedeEditar = sesion.tienePermiso("producto.gestionar");

  const id = editando?.id;
  const cargarUso = useCallback(() => {
    if (!id) return;
    api.get<UsoCaracteristica>(`/caracteristicas/${id}/uso`)
      .then((u) => setUso({ articulos: u?.articulos ?? 0, familias: u?.familias ?? [], valores: u?.valores ?? [] }))
      .catch((e: Error) => setErrorUso(e.message));
  }, [id]);
  useEffect(cargarUso, [cargarUso]);

  const set = <K extends keyof FormularioCaracteristica>(campo: K, valor: FormularioCaracteristica[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const total = uso?.articulos ?? editando?.articulos ?? 0;

  async function guardar() {
    let datos: ReturnType<typeof cuerpoCaracteristica>;
    try {
      datos = cuerpoCaracteristica(form);
    } catch (e) {
      if (e instanceof ErrorCaracteristica) throw new ErrorFicha(e.message, e.pestana);
      throw e;
    }
    if (!editando) {
      const nueva = await api.post<Caracteristica>("/caracteristicas", datos).catch((e: Error) => { throw new ErrorFicha(e.message, "datos"); });
      onGuardado(nueva, `Característica «${datos.nombre}» dada de alta.`);
      return;
    }

    // Un valor con otro nombre se cambia antes, en los artículos que lo tienen; lo demás, después.
    const cambios = form.tipo === "Lista" && editando.tipo === "Lista" ? planValores(form.valores).cambios : [];
    let tocados = 0;
    for (const { clave, de, a } of cambios) {
      try {
        const r = await api.post<{ caracteristica: Caracteristica; valor: string; articulos: number }>(`/caracteristicas/${editando.id}/valores/cambiar`, { de, a });
        tocados += r?.articulos ?? 0;
        const queda = r?.valor ?? a;
        setForm((f) => ({
          ...f,
          valores: f.valores.some((v) => v.clave !== clave && v.original !== null && iguales(v.original, queda))
            ? f.valores.filter((v) => v.clave !== clave)
            : f.valores.map((v) => (v.clave === clave ? { ...v, original: queda, valor: queda } : v)),
        }));
      } catch (e) {
        cargarUso();
        onCambio();
        throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo cambiar el valor.", "valores");
      }
    }
    try {
      const guardada = await api.put<Caracteristica>(`/caracteristicas/${editando.id}`, datos);
      onGuardado(guardada ?? editando, `Característica guardada.${tocados > 0 ? ` El valor ha cambiado en ${enArticulos(tocados)}.` : ""}`);
    } catch (e) {
      if (cambios.length > 0) onCambio();
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, e instanceof ApiError && e.codigo?.startsWith("caracteristica.valor") ? "valores" : "datos");
    }
  }

  /** Baja o alta: queda hecho al momento, con la ficha abierta. */
  async function cambiarEstado(activa: boolean) {
    if (!editando) return;
    const quedo = await api.post<Caracteristica>(`/caracteristicas/${editando.id}/${activa ? "reactivar" : "baja"}`, {});
    setEditando({ ...editando, ...quedo, activa });
    setDialogo(null);
    onCambio();
  }

  async function eliminar() {
    if (!editando) return;
    try {
      await api.del(`/caracteristicas/${editando.id}`);
    } catch (e) {
      if (e instanceof ApiError && e.codigo?.endsWith(".en_uso")) return setDialogo({ enUso: e.message });
      throw e;
    }
    setDialogo(null);
    onGuardado(undefined, `Característica «${editando.nombre}» eliminada.`);
  }

  const subtitulo = editando ? (
    <>
      <span>{nombreTipo(editando.tipo)}</span>
      <span>· {total ? enArticulos(total) : "Sin artículos"}</span>
      {!editando.activa && <span className="pill err">De baja</span>}
    </>
  ) : undefined;

  const acciones = editando && puedeEditar ? (
    <>
      {editando.activa ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void cambiarEstado(true)}>Reactivar</button>
      )}
      <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>
    </>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Nombre" id="ca_nombre" ancho={4} obligatorio>
            <input id="ca_nombre" maxLength={60} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="Tipo" id="ca_tipo" ancho={2}>
            <select id="ca_tipo" value={form.tipo} disabled={total > 0} title={total > 0 ? "Con valores en artículos, el tipo no cambia" : undefined}
              onChange={(e) => set("tipo", e.target.value as TipoCaracteristica)}>
              {TIPOS_CARACTERISTICA.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
            </select>
          </Campo>
          {form.tipo === "Numero" && (
            <>
              <Campo etiqueta="Unidad" id="ca_unidad" ancho={1}>
                <input id="ca_unidad" maxLength={15} value={form.unidad} onChange={(e) => set("unidad", e.target.value)} />
              </Campo>
              <Campo etiqueta="Decimales" id="ca_decimales" ancho={1}>
                <select id="ca_decimales" value={form.decimales} onChange={(e) => set("decimales", e.target.value)}>
                  {["0", "1", "2", "3", "4", "5", "6"].map((d) => <option key={d} value={d}>{d}</option>)}
                </select>
              </Campo>
              <Campo etiqueta="Mínimo" id="ca_minimo" ancho={2}>
                <input id="ca_minimo" className="num" inputMode="decimal" value={form.minimo} onChange={(e) => set("minimo", e.target.value)} />
              </Campo>
              <Campo etiqueta="Máximo" id="ca_maximo" ancho={2}>
                <input id="ca_maximo" className="num" inputMode="decimal" value={form.maximo} onChange={(e) => set("maximo", e.target.value)} />
              </Campo>
            </>
          )}
          <Campo etiqueta="Observaciones internas" id="ca_obs" ancho={6}>
            <textarea id="ca_obs" rows={3} maxLength={500} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={{ ...editando, activo: editando.activa }} prefijo="ca" />}
        </div>
      ),
    },
    ...(form.tipo === "Lista"
      ? [{
          id: "valores",
          titulo: `Valores${form.valores.length ? ` (${form.valores.length})` : ""}`,
          contenido: (
            <PestanaValores filas={form.valores} uso={uso} puedeEditar={puedeEditar} admiteNuevos={form.admiteValoresNuevos}
              onFilas={(valores) => set("valores", valores)} onAdmiteNuevos={(v) => set("admiteValoresNuevos", v)} />
          ),
        }]
      : []),
    ...(editando
      ? [
          {
            id: "familias",
            titulo: `Familias${uso?.familias.length ? ` (${uso.familias.length})` : ""}`,
            contenido: errorUso ? <p className="ayuda-error" role="alert">{errorUso}</p> : !uso ? <p className="vacio-ficha">Cargando…</p> : uso.familias.length === 0 ? (
              <p className="vacio-ficha">No la lleva ninguna familia. Se añade en la ficha de cada una, en la pestaña Características.</p>
            ) : (
              <table className="tabla-ficha" aria-label="Familias que la llevan">
                <thead><tr><th>Código</th><th>Familia</th><th>Obligatoria</th></tr></thead>
                <tbody>
                  {uso.familias.map((f) => (
                    <tr key={f.id}>
                      <td className="mono" data-titulo="Código">{f.codigo}</td>
                      <td data-titulo="Familia">
                        {onAbrirFamilia ? <button type="button" className="enlace" onClick={() => onAbrirFamilia(f.id)}>{f.rutaCompleta}</button> : f.rutaCompleta}
                        {!f.activo && <span className="pill err">De baja</span>}
                      </td>
                      <td data-titulo="Obligatoria">{f.obligatoria ? "Sí" : "No"}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            ),
          },
          { id: "articulos", titulo: `Artículos${total ? ` (${total})` : ""}`, contenido: <PestanaArticulos id={editando.id} numerica={editando.tipo === "Numero"} onAbrirArticulo={onAbrirArticulo} /> },
        ]
      : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : "Nueva característica"} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar}
        acciones={acciones} soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {editando && (dialogo === "baja" || (typeof dialogo === "object" && dialogo)) && (
        <Confirmacion titulo={dialogo === "baja" ? `Dar de baja «${editando.nombre}»` : `No se puede eliminar «${editando.nombre}»`}
          textoAceptar="Dar de baja" onAceptar={editando.activa ? () => cambiarEstado(false) : undefined} onCancelar={() => setDialogo(null)}>
          {dialogo === "baja"
            ? `No se ofrece ni se exige en los artículos.${total > 0 ? " Los que tienen un valor lo conservan." : ""}`
            : editando.activa ? dialogo.enUso : `${dialogo.enUso.split(" Puedes darla de baja")[0]} Ya está de baja: no se ofrece.`}
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
          Solo es posible si no la llevan familias, artículos ni variantes.
        </Confirmacion>
      )}
    </>
  );
}

/** Los valores de una lista: su orden, su nombre y cuántos artículos los tienen. Solo se quita el que no tiene ninguno. */
function PestanaValores({ filas, uso, puedeEditar, admiteNuevos, onFilas, onAdmiteNuevos }: {
  filas: FilaValor[];
  uso: UsoCaracteristica | null;
  puedeEditar: boolean;
  admiteNuevos: boolean;
  onFilas: (filas: FilaValor[]) => void;
  onAdmiteNuevos: (v: boolean) => void;
}) {
  const [nuevos, setNuevos] = useState("");
  const [aviso, setAviso] = useState("");
  const cuantos = (f: FilaValor) => (f.original === null ? 0 : uso?.valores.find((v) => iguales(v.valor, f.original as string))?.articulos ?? 0);

  function anadir() {
    const sin: string[] = [];
    const lista = [...filas];
    for (const v of separarValores(nuevos)) {
      if (lista.some((f) => iguales(f.valor, v))) sin.push(v);
      else lista.push(filaValor(v));
    }
    onFilas(lista);
    setNuevos("");
    setAviso(sin.length ? `Ya ${sin.length === 1 ? "estaba" : "estaban"}: ${sin.join(", ")}.` : "");
  }
  function mover(i: number, a: number) {
    const lista = [...filas];
    lista.splice(a, 0, ...lista.splice(i, 1));
    onFilas(lista);
  }

  return (
    <>
      {filas.length === 0 ? <p className="vacio-ficha">Sin valores.</p> : (
        <table className="tabla-ficha tabla-valores" aria-label="Valores">
          <thead><tr><th>Valor</th><th className="num">Artículos</th>{puedeEditar && <th aria-label="Acciones" />}</tr></thead>
          <tbody>
            {filas.map((f, i) => {
              const n = cuantos(f);
              const otra = seUneCon(f, filas);
              const cambia = f.original !== null && f.valor.trim() !== f.original;
              return (
                <tr key={f.clave}>
                  <td data-titulo="Valor">
                    <input aria-label={`Valor ${i + 1}`} maxLength={80} value={f.valor} onChange={(e) => onFilas(filas.map((x) => (x.clave === f.clave ? { ...x, valor: e.target.value } : x)))} />
                    {otra ? <p className="nota-campo">«{f.original}» se une con «{otra.valor.trim()}»{n > 0 ? `, también en ${enArticulos(n)}` : ""}.</p>
                      : cambia && n > 0 && <p className="nota-campo">«{f.original}» cambia también en {enArticulos(n)}.</p>}
                  </td>
                  <td className="num" data-titulo="Artículos">{n || "—"}</td>
                  {puedeEditar && (
                    <td className="acciones-fila">
                      <button type="button" className="btn small ghost" aria-label={`Subir ${f.valor}`} disabled={i === 0} onClick={() => mover(i, i - 1)}>↑</button>
                      <button type="button" className="btn small ghost" aria-label={`Bajar ${f.valor}`} disabled={i === filas.length - 1} onClick={() => mover(i, i + 1)}>↓</button>
                      <button type="button" className="btn small ghost" aria-label={`Quitar ${f.valor}`} disabled={n > 0} title={n > 0 ? "Lo tienen artículos: cámbialo por otro valor" : undefined}
                        onClick={() => onFilas(filas.filter((x) => x.clave !== f.clave))}>Quitar</button>
                    </td>
                  )}
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
      {puedeEditar && (
        <>
          <div className="rejilla" style={{ marginTop: 14 }}>
            <Campo etiqueta="Valores nuevos, uno por línea o separados por comas" id="ca_nuevos" ancho={4}>
              <textarea id="ca_nuevos" rows={2} value={nuevos} onChange={(e) => setNuevos(e.target.value)} />
            </Campo>
          </div>
          {aviso && <p className="nota-campo" role="status">{aviso}</p>}
          <div className="pie-lista">
            <button type="button" className="btn small secondary" disabled={!nuevos.trim()} onClick={anadir}>Añadir</button>
            {filas.length > 1 && (
              <button type="button" className="btn small ghost" onClick={() => onFilas([...filas].sort((a, b) => a.valor.localeCompare(b.valor, "es", { numeric: true })))}>Ordenar de la A a la Z</button>
            )}
          </div>
        </>
      )}
      <label className="casilla">
        <input type="checkbox" checked={admiteNuevos} disabled={!puedeEditar} onChange={(e) => onAdmiteNuevos(e.target.checked)} />
        En los artículos se puede escribir un valor que no está, y se añade a la lista
      </label>
    </>
  );
}

/** Los artículos que tienen valor hoy, con filtro por valor. */
function PestanaArticulos({ id, numerica, onAbrirArticulo }: { id: string; numerica: boolean; onAbrirArticulo?: (id: string) => void }) {
  const [articulos, setArticulos] = useState<ArticuloConCaracteristica[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    api.get<ArticuloConCaracteristica[]>(`/caracteristicas/${id}/articulos`).then((l) => setArticulos(l ?? [])).catch((e: Error) => setError(e.message));
  }, [id]);
  const columnas: Columna<ArticuloConCaracteristica>[] = useMemo(
    () => [
      { clave: "codigo", titulo: "Código", valor: (a) => a.referencia ?? "", render: (a) => <span className="mono">{a.referencia}</span> },
      { clave: "nombre", titulo: "Artículo", valor: (a) => a.nombre, render: (a) => <>{a.nombre}{!a.activo && <span className="pill err marca-baja">De baja</span>}</> },
      numerica
        ? { clave: "valor", titulo: "Valor", numerica: true, valor: (a) => a.numero, render: (a) => a.texto }
        : { clave: "valor", titulo: "Valor", filtro: "opciones", valor: (a) => a.texto, render: (a) => a.texto },
      { clave: "desde", titulo: "Desde", valor: (a) => a.desde, render: (a) => (a.desde ? fecha(a.desde) : "") },
    ],
    [numerica],
  );
  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!articulos) return <p className="vacio-ficha">Cargando…</p>;
  return (
    <DataTable columnas={columnas} filas={articulos} nombres={["artículo", "artículos"]} exportarComo="articulos-caracteristica" claveFila={(a) => a.productoId}
      onFila={onAbrirArticulo && ((a) => onAbrirArticulo(a.productoId))} vacio="Ningún artículo tiene valor hoy." />
  );
}
