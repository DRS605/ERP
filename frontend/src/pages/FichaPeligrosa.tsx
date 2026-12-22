import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useIr } from "../lib/ruta";
import { cantidad } from "../lib/format";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import {
  CLASES_ADR, cuerpoPeligrosa, formularioPeligrosa, nombreClase, nombrePeligrosa, nombreRegimen, textoExencion, unidadesMedida, type ArticulosPeligrosos, type FormularioPeligrosa, type MercanciaPeligrosa,
} from "../lib/peligrosas";

interface Props {
  /** La mercancía a editar; null para darla de alta. */
  mercancia: MercanciaPeligrosa | null;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la mercancía como quedó y el mensaje para el usuario. */
  onGuardado: (mercancia: MercanciaPeligrosa | undefined, mensaje: string) => void;
  pestana?: string;
}

/** Ficha de una mercancía peligrosa: lo que dice de ella la lista del ADR, cómo sale en la carta de porte y qué artículos la llevan. */
export function FichaPeligrosa({ mercancia, onCerrar, onGuardado, pestana }: Props) {
  const [form, setForm] = useState(() => formularioPeligrosa(mercancia));
  const [eliminando, setEliminando] = useState(false);
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const set = <K extends keyof FormularioPeligrosa>(campo: K, valor: FormularioPeligrosa[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  async function guardar() {
    try {
      const datos = cuerpoPeligrosa(form);
      const guardada = mercancia ? await api.put<MercanciaPeligrosa>(`/mercancias-peligrosas/${mercancia.id}`, datos) : await api.post<MercanciaPeligrosa>("/mercancias-peligrosas", datos);
      onGuardado(guardada ?? mercancia ?? undefined, mercancia ? "Mercancía guardada." : `${guardada ? nombrePeligrosa(guardada) : "Mercancía"} dada de alta.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  const n = mercancia?.articulos ?? 0;
  const texto = (campo: "codigoClasificacion" | "etiquetas" | "codigoTunel" | "cantidadLimitada" | "disposicionesEspeciales" | "numeroPeligro", etiqueta: string, id: string, largo: number) => (
    <Campo etiqueta={etiqueta} id={id}>
      <input id={id} maxLength={largo} value={form[campo]} onChange={(e) => set(campo, e.target.value)} />
    </Campo>
  );
  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Número ONU" id="mp_onu" obligatorio>
            <input id="mp_onu" className="mono" maxLength={12} value={form.numeroOnu} onChange={(e) => set("numeroOnu", e.target.value)} />
          </Campo>
          <Campo etiqueta="Clase" id="mp_clase" obligatorio>
            <select id="mp_clase" value={form.clase} onChange={(e) => set("clase", e.target.value)}>
              <option value="" />
              {CLASES_ADR.map((c) => <option key={c.valor} value={c.valor}>{c.valor} · {c.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Grupo de embalaje" id="mp_grupo">
            <select id="mp_grupo" value={form.grupoEmbalaje} onChange={(e) => set("grupoEmbalaje", e.target.value)}>
              <option value="">No tiene</option>
              <option value="I">I · Muy peligrosa</option>
              <option value="II">II · Medianamente peligrosa</option>
              <option value="III">III · Poco peligrosa</option>
            </select>
          </Campo>
          <Campo etiqueta="Designación oficial de transporte" id="mp_designacion" ancho={6} obligatorio>
            <textarea id="mp_designacion" rows={2} maxLength={600} value={form.designacion} onChange={(e) => set("designacion", e.target.value)} />
          </Campo>
          <h3 className="seccion-ficha">Transporte</h3>
          {texto("codigoClasificacion", "Código de clasificación", "mp_codigo", 20)}
          {texto("etiquetas", "Etiquetas", "mp_etiquetas", 20)}
          <Campo etiqueta="Categoría de transporte" id="mp_categoria">
            <select id="mp_categoria" value={form.categoriaTransporte} onChange={(e) => set("categoriaTransporte", e.target.value)}>
              <option value="">No tiene</option>
              <option value="0">0 · Siempre con todo el ADR</option>
              <option value="1">1 · Hasta 20 por vehículo</option>
              <option value="2">2 · Hasta 333 por vehículo</option>
              <option value="3">3 · Hasta 1.000 por vehículo</option>
              <option value="4">4 · Sin límite</option>
            </select>
          </Campo>
          {texto("codigoTunel", "Restricción en túneles", "mp_tunel", 10)}
          {texto("cantidadLimitada", "Cantidad limitada por envase", "mp_limitada", 20)}
          <Campo etiqueta="Se mide en" id="mp_medida">
            <select id="mp_medida" value={form.medida} onChange={(e) => set("medida", e.target.value)}>
              {!mercancia && <option value="">Según lo que sea</option>}
              <option value="Litros">Litros</option>
              <option value="Kilos">Kilos</option>
            </select>
          </Campo>
          {texto("disposicionesEspeciales", "Disposiciones especiales", "mp_disposiciones", 200)}
          {texto("numeroPeligro", "Número de peligro (panel naranja)", "mp_peligro", 5)}
          <div className="campo campo-casilla ancho-2">
            <label className="casilla" htmlFor="mp_activa">
              <input id="mp_activa" type="checkbox" checked={form.activa} onChange={(e) => set("activa", e.target.checked)} />
              Se puede poner en los artículos
            </label>
          </div>
          {mercancia && (
            <div className="nota-campo nota-fila nota-adr" role="note">
              <p>En la carta de porte: <strong>{mercancia.enCarta}</strong></p>
              {mercancia.pideNombreTecnico && <p>Es una designación genérica: en cada artículo hay que decir qué contiene.</p>}
              {textoExencion(mercancia) && <p>{textoExencion(mercancia)}</p>}
            </div>
          )}
          <Campo etiqueta="Observaciones" id="mp_obs" ancho={6}>
            <textarea id="mp_obs" rows={2} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {mercancia && <SeccionRegistro tercero={{ ...mercancia, nombre: nombrePeligrosa(mercancia), activo: mercancia.activa }} prefijo="mp" />}
        </div>
      ),
    },
    ...(mercancia ? [{ id: "articulos", titulo: `Artículos${n ? ` (${n})` : ""}`, contenido: <Articulos mercanciaId={mercancia.id} /> }] : []),
  ];

  return (
    <>
      <Ficha titulo={mercancia ? nombrePeligrosa(mercancia) : "Nueva mercancía peligrosa"} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} soloLectura={!puedeEditar}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined}
        subtitulo={mercancia ? (
          <>
            <span>Clase {mercancia.clase}, {nombreClase(mercancia.clase).toLowerCase()}</span>
            {!mercancia.activa && <span className="pill err">De baja</span>}
          </>
        ) : undefined}
        acciones={mercancia && puedeEditar ? <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar</button> : undefined} />
      {mercancia && eliminando && (n > 0 ? (
        <Confirmacion titulo={`No se puede eliminar ${nombrePeligrosa(mercancia)}`} onCancelar={() => setEliminando(false)}>
          La {n === 1 ? "lleva 1 artículo" : `llevan ${cantidad(n)} artículos`}. Quítala antes de su ficha o déjala de baja.
        </Confirmacion>
      ) : (
        <Confirmacion titulo={`Eliminar ${nombrePeligrosa(mercancia)}`} textoAceptar="Eliminar" peligro onCancelar={() => setEliminando(false)}
          onAceptar={async () => {
            await api.del(`/mercancias-peligrosas/${mercancia.id}`);
            onGuardado(undefined, `${nombrePeligrosa(mercancia)} eliminada.`);
          }}>
          No la lleva ningún artículo. Se elimina del todo.
        </Confirmacion>
      ))}
    </>
  );
}

function Articulos({ mercanciaId }: { mercanciaId: string }) {
  const ir = useIr();
  const [lista, setLista] = useState<ArticulosPeligrosos | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<ArticulosPeligrosos>(`/mercancias-peligrosas/articulos?mercanciaId=${mercanciaId}`).then((l) => vigente && setLista(l ?? { total: 0, articulos: [] })).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [mercanciaId]);
  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!lista) return <p className="vacio-ficha">Cargando…</p>;
  if (lista.total === 0) return <p className="vacio-ficha">No la lleva ningún artículo.</p>;
  return (
    <>
      <table className="tabla-ficha" aria-label="Artículos con esta mercancía">
        <thead><tr><th>Código</th><th>Artículo</th><th>Transporte</th><th className="num">Por unidad</th><th>En la carta de porte</th><th>Le falta</th></tr></thead>
        <tbody>
          {lista.articulos.map((a) => (
            <tr key={a.id}>
              <td className="mono" data-titulo="Código">{a.codigo ?? "—"}</td>
              <td data-titulo="Artículo">
                {ir ? <button type="button" className="enlace" onClick={() => ir(`/productos/${a.id}?pestana=unidades`)}>{a.nombre}</button> : a.nombre}
                {!a.activo && <span className="pill err marca-baja">De baja</span>}
              </td>
              <td data-titulo="Transporte">{nombreRegimen(a.regimen)}</td>
              <td className="num" data-titulo="Por unidad">{a.cantidad === null ? "—" : `${cantidad(a.cantidad)} ${unidadesMedida(a.medida)} por ${a.unidad}`}</td>
              <td className="texto" data-titulo="En la carta de porte">{a.regimen === "Completo" ? a.enCarta : "—"}</td>
              <td data-titulo="Le falta">{a.faltan.length ? <span className="mal">{a.faltan.join(", ")}</span> : <span className="pill ok">Nada</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {lista.total > lista.articulos.length && <p className="nota-campo">Se muestran los {cantidad(lista.articulos.length)} primeros de {cantidad(lista.total)}.</p>}
    </>
  );
}
