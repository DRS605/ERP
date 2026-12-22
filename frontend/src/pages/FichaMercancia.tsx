import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useIr } from "../lib/ruta";
import { cantidad, fecha } from "../lib/format";
import { nombreDePais } from "../lib/paises";
import { Buscador } from "../components/Buscador";
import { DescripcionMercancia } from "../components/DescripcionMercancia";
import { Modal } from "../components/Modal";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import {
  buscarMercancias, codigoConEspacios, cuerpoMercancia, formularioMercancia, useUnidadesSuplementarias, type CodigoMercancia, type FormularioMercancia, type UsoMercancia,
} from "../lib/mercancias";

interface Props {
  /** El código a editar; null para darlo de alta. */
  mercancia: CodigoMercancia | null;
  onCerrar: () => void;
  /** Guardado, eliminado o sustituido: la ficha se cierra; el código como quedó y el mensaje para el usuario. */
  onGuardado: (mercancia: CodigoMercancia | undefined, mensaje: string) => void;
  pestana?: string;
}

const cuantos = (n: number, uno: string, varios: string) => (n === 1 ? `1 ${uno}` : `${cantidad(n)} ${varios}`);

/** Ficha de un código de mercancía: qué es, en qué unidad se declara, hasta cuándo vale y quién lo lleva. */
export function FichaMercancia({ mercancia, onCerrar, onGuardado, pestana }: Props) {
  const [form, setForm] = useState(() => formularioMercancia(mercancia));
  const [abierto, setAbierto] = useState<"sustituir" | "eliminar" | null>(null);
  const unidades = useUnidadesSuplementarias();
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const set = <K extends keyof FormularioMercancia>(campo: K, valor: FormularioMercancia[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const { uso, error } = useUso(mercancia?.id);

  async function guardar() {
    try {
      const datos = cuerpoMercancia(form);
      const guardado = mercancia ? await api.put<CodigoMercancia>(`/codigos-mercancia/${mercancia.id}`, datos) : await api.post<CodigoMercancia>("/codigos-mercancia", datos);
      onGuardado(guardado ?? mercancia ?? undefined, mercancia ? "Código guardado." : `Código ${codigoConEspacios(datos.codigo)} dado de alta.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  const n = mercancia?.articulos ?? 0;
  const deFamilias = mercancia?.familias ?? 0;
  const cambiaCodigo = !!mercancia && n + deFamilias > 0 && codigoConEspacios(form.codigo) !== codigoConEspacios(mercancia.codigo);
  const cambiaUnidad = !!mercancia && n > 0 && form.unidadSuplementaria !== (mercancia.unidadSuplementaria ?? "");
  const quienes = [n ? cuantos(n, "artículo", "artículos") : "", deFamilias ? cuantos(deFamilias, "familia", "familias") : ""].filter(Boolean).join(" y ");
  // Una unidad que ya no está en la lista se conserva.
  const conocida = !form.unidadSuplementaria || unidades.some((u) => u.codigo === form.unidadSuplementaria);
  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código (NC o TARIC)" id="mn_codigo" obligatorio>
            <input id="mn_codigo" className="mono" inputMode="numeric" maxLength={14} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} onBlur={() => set("codigo", codigoConEspacios(form.codigo))} />
          </Campo>
          <Campo etiqueta="Unidad suplementaria" id="mn_unidad">
            <select id="mn_unidad" value={form.unidadSuplementaria} onChange={(e) => set("unidadSuplementaria", e.target.value)}>
              <option value="">No lleva: solo kilos</option>
              {!conocida && <option value={form.unidadSuplementaria}>{form.unidadSuplementaria}</option>}
              {unidades.map((u) => <option key={u.codigo} value={u.codigo}>{u.codigo} · {u.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Vale hasta" id="mn_hasta">
            <input id="mn_hasta" type="date" value={form.vigenteHasta} onChange={(e) => set("vigenteHasta", e.target.value)} />
          </Campo>
          {cambiaCodigo && <p className="nota-campo nota-fila" role="note">Al guardar, cambia también en {quienes}.</p>}
          {cambiaUnidad && <p className="nota-campo nota-fila" role="note">Las unidades suplementarias escritas en sus artículos se quitan: eran de la otra unidad.</p>}
          <Campo etiqueta="Descripción" id="mn_descripcion" ancho={6}>
            <textarea id="mn_descripcion" rows={4} maxLength={1000} value={form.descripcion} onChange={(e) => set("descripcion", e.target.value)} />
          </Campo>
          <Campo etiqueta="Observaciones" id="mn_obs" ancho={6}>
            <textarea id="mn_obs" rows={2} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {mercancia && <SeccionRegistro tercero={{ ...mercancia, nombre: mercancia.codigo, activo: true }} prefijo="mn" />}
        </div>
      ),
    },
    ...(mercancia
      ? [
          { id: "articulos", titulo: `Artículos${n ? ` (${n})` : ""}`, contenido: error ? <p className="ayuda-error" role="alert">{error}</p> : <Articulos uso={uso} /> },
          { id: "familias", titulo: `Familias${deFamilias ? ` (${deFamilias})` : ""}`, contenido: error ? <p className="ayuda-error" role="alert">{error}</p> : <Familias uso={uso} /> },
        ]
      : []),
  ];

  return (
    <>
      <Ficha titulo={mercancia ? codigoConEspacios(mercancia.codigo) : "Nuevo código de mercancía"} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} soloLectura={!puedeEditar}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined}
        subtitulo={mercancia ? (
          <>
            {mercancia.nombreUnidad && <span>{mercancia.nombreUnidad} ({mercancia.unidadSuplementaria})</span>}
            {mercancia.caducado && <span className="pill err">Dejó de valer el {fecha(mercancia.vigenteHasta)}</span>}
          </>
        ) : undefined}
        acciones={mercancia && puedeEditar ? (
          <>
            <button type="button" className="btn small terciario" onClick={() => setAbierto("sustituir")}>Sustituir por otro</button>
            <button type="button" className="btn small terciario peligro" onClick={() => setAbierto("eliminar")}>Eliminar</button>
          </>
        ) : undefined} />
      {mercancia && abierto === "sustituir" && <Sustituir mercancia={mercancia} quienes={quienes} onCancelar={() => setAbierto(null)} onSustituido={onGuardado} />}
      {mercancia && abierto === "eliminar" && (quienes ? (
        <Confirmacion titulo={`No se puede eliminar el código ${codigoConEspacios(mercancia.codigo)}`} onCancelar={() => setAbierto(null)}>
          Lo {n + deFamilias === 1 ? "lleva" : "llevan"} {quienes}. Sustitúyelo antes por otro.
        </Confirmacion>
      ) : (
        <Confirmacion titulo={`Eliminar el código ${codigoConEspacios(mercancia.codigo)}`} textoAceptar="Eliminar" peligro onCancelar={() => setAbierto(null)}
          onAceptar={async () => {
            await api.del(`/codigos-mercancia/${mercancia.id}`);
            onGuardado(undefined, `Código ${codigoConEspacios(mercancia.codigo)} eliminado.`);
          }}>
          No lo lleva ningún artículo ni ninguna familia. Se elimina del todo.
        </Confirmacion>
      ))}
    </>
  );
}

function useUso(id: string | undefined) {
  const [uso, setUso] = useState<UsoMercancia | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    if (!id) return;
    let vigente = true;
    api.get<UsoMercancia>(`/codigos-mercancia/${id}/uso`).then((u) => vigente && setUso(u ?? { articulos: { total: 0, articulos: [] }, familias: [] })).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  return { uso, error };
}

function Sustituir({ mercancia, quienes, onCancelar, onSustituido }: { mercancia: CodigoMercancia; quienes: string; onCancelar: () => void; onSustituido: Props["onGuardado"] }) {
  const [destino, setDestino] = useState<CodigoMercancia | null>(null);
  const buscar = useCallback((texto: string) => buscarMercancias(texto).then((l) => l.filter((c) => c.id !== mercancia.id && !c.caducado)), [mercancia.id]);
  async function sustituir() {
    if (!destino) throw new Error("Elige el código que lo sustituye.");
    const quedo = await api.post<CodigoMercancia>(`/codigos-mercancia/${mercancia.id}/sustituir/${destino.id}`, {});
    onSustituido(quedo ?? destino, `El código ${codigoConEspacios(mercancia.codigo)} se ha sustituido por el ${codigoConEspacios(destino.codigo)}.`);
  }
  const n = mercancia.articulos + mercancia.familias;
  return (
    <Modal titulo={`Sustituir el código ${codigoConEspacios(mercancia.codigo)}`} textoGuardar="Sustituir" onGuardar={sustituir} onCerrar={onCancelar}>
      <label htmlFor="mn_destino">Código que lo sustituye</label>
      {destino ? (
        <div className="elegido">
          <span><span className="mono codigo-mercancia">{codigoConEspacios(destino.codigo)}</span><DescripcionMercancia texto={destino.descripcion} /></span>
          <button type="button" className="btn small secondary" onClick={() => setDestino(null)}>Cambiar</button>
        </div>
      ) : (
        <div className="buscador-en-linea">
          <Buscador id="mn_destino" buscar={buscar} onElegir={setDestino} autoFocus etiqueta="Códigos encontrados" nada="Ningún código vigente coincide."
            fila={(c) => <><span className="mono">{codigoConEspacios(c.codigo)}</span><DescripcionMercancia texto={c.descripcion} /></>} />
        </div>
      )}
      <p className="nota-precios">
        {quienes && `${quienes[0].toUpperCase()}${quienes.slice(1)} ${n === 1 ? "pasa" : "pasan"} al nuevo. `}El {codigoConEspacios(mercancia.codigo)} deja de valer desde hoy.
        {destino && mercancia.articulos > 0 && destino.unidadSuplementaria !== mercancia.unidadSuplementaria && " Las unidades suplementarias escritas en sus artículos se quitan: eran de la otra unidad."}
      </p>
    </Modal>
  );
}

function Articulos({ uso }: { uso: UsoMercancia | null }) {
  const ir = useIr();
  if (!uso) return <p className="vacio-ficha">Cargando…</p>;
  const { total, articulos } = uso.articulos;
  if (total === 0) return <p className="vacio-ficha">No lo lleva ningún artículo.</p>;
  return (
    <>
      <table className="tabla-ficha" aria-label="Artículos con este código">
        <thead><tr><th>Código</th><th>Artículo</th><th className="num">Peso neto (kg)</th><th>Origen</th><th className="num">Unidades suplementarias</th><th>Le falta</th></tr></thead>
        <tbody>
          {articulos.map((a) => (
            <tr key={a.id}>
              <td className="mono" data-titulo="Código">{a.codigo ?? "—"}</td>
              <td data-titulo="Artículo">
                {ir ? <button type="button" className="enlace" onClick={() => ir(`/productos/${a.id}?pestana=unidades`)}>{a.nombre}</button> : a.nombre}
                {!a.activo && <span className="pill err marca-baja">De baja</span>}
              </td>
              <td className="num" data-titulo="Peso neto (kg)">{a.pesoNeto === null ? "—" : cantidad(a.pesoNeto)}</td>
              <td data-titulo="Origen">{a.paisOrigen ? nombreDePais(a.paisOrigen) : "—"}</td>
              <td className="num" data-titulo="Unidades suplementarias">{a.factor === null ? "—" : `${cantidad(a.factor)} ${a.unidadSuplementaria} por ${a.unidad}`}</td>
              <td data-titulo="Le falta">{a.faltan.length ? <span className="mal">{a.faltan.join(", ")}</span> : <span className="pill ok">Nada</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {total > articulos.length && <p className="nota-campo">Se muestran los {articulos.length} primeros de {total}.</p>}
    </>
  );
}

function Familias({ uso }: { uso: UsoMercancia | null }) {
  const ir = useIr();
  if (!uso) return <p className="vacio-ficha">Cargando…</p>;
  if (uso.familias.length === 0) return <p className="vacio-ficha">Ninguna familia se lo pone a sus artículos nuevos.</p>;
  return (
    <table className="tabla-ficha" aria-label="Familias con este código">
      <thead><tr><th>Código</th><th>Familia</th></tr></thead>
      <tbody>
        {uso.familias.map((f) => (
          <tr key={f.id}>
            <td className="mono" data-titulo="Código">{f.codigo ?? "—"}</td>
            <td data-titulo="Familia">{ir ? <button type="button" className="enlace" onClick={() => ir(`/familias/${f.id}`)}>{f.nombre}</button> : f.nombre}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
