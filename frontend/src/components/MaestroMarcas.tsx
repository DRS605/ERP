import { useCallback, useEffect, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { useIr } from "../lib/ruta";
import type { UsoMarca } from "../lib/marcas";
import { Confirmacion } from "./BajaTercero";

interface Registro {
  id: string;
  nombre: string;
  articulos: number;
}

interface PropsAcciones<T extends Registro> {
  /** «marca» o «fabricante». */
  que: "marca" | "fabricante";
  registro: T;
  activo: boolean;
  /** Por qué no se puede eliminar, aparte de sus artículos. */
  enUso?: string;
  onActualizado: (registro: T) => void;
  /** Eliminado o unificado: la ficha se cierra. */
  onTerminado: (quedo: T | undefined, mensaje: string) => void;
}

/**
 * Lo que se hace con una marca o un fabricante además de cambiar sus datos: darlo de baja, unificarlo con otro repetido y
 * eliminarlo. Devuelve los botones de la ficha y el diálogo abierto.
 */
export function useAccionesMarca<T extends Registro>({ que, registro, activo, enUso, onActualizado, onTerminado }: PropsAcciones<T>): { botones: ReactNode; dialogo: ReactNode } {
  const [abierto, setAbierto] = useState<"baja" | "unificar" | "eliminar" | null>(null);
  const [otros, setOtros] = useState<T[]>([]);
  const [destino, setDestino] = useState("");
  const [error, setError] = useState("");
  const base = que === "marca" ? "/marcas" : "/fabricantes";
  // «La» marca, «el» fabricante.
  const [lo, ella, otro] = que === "marca" ? ["la", "ella", "otra"] : ["lo", "él", "otro"];
  const cerrar = () => setAbierto(null);

  useEffect(() => {
    if (abierto !== "unificar") return;
    setDestino("");
    api.get<T[]>(`${base}?${que === "marca" ? "soloActivas" : "soloActivos"}=true`)
      .then((l) => setOtros((Array.isArray(l) ? l : []).filter((x) => x.id !== registro.id))).catch(() => setOtros([]));
  }, [abierto, base, que, registro.id]);

  async function estado(accion: "baja" | "reactivar") {
    const r = await api.post<T>(`${base}/${registro.id}/${accion}`, {});
    if (r) onActualizado(r);
    cerrar();
  }

  async function unificar() {
    const elegido = otros.find((x) => x.id === destino);
    if (!elegido) throw new Error(que === "marca" ? "Selecciona la marca de destino." : "Selecciona el fabricante de destino.");
    const quedo = await api.post<T>(`${base}/${registro.id}/unificar/${elegido.id}`, {});
    cerrar();
    onTerminado(quedo ?? elegido, `«${registro.nombre}» se ha unificado con «${elegido.nombre}».`);
  }

  async function eliminar() {
    await api.del(`${base}/${registro.id}`);
    cerrar();
    onTerminado(undefined, `«${registro.nombre}» se ha eliminado.`);
  }

  const n = registro.articulos;
  const articulos = n === 1 ? "1 artículo" : `${n} artículos`;
  const uso = n > 0 ? `${lo === "la" ? "La" : "Lo"} ${n === 1 ? "lleva" : "llevan"} ${articulos}.` : enUso;

  const botones = (
    <>
      {error && <span className="ayuda-error" role="alert">{error}</span>}
      <button type="button" className="btn small terciario" onClick={() => setAbierto("unificar")}>Unificar con {otro}</button>
      {activo
        ? <button type="button" className="btn small terciario" onClick={() => setAbierto("baja")}>Dar de baja</button>
        : <button type="button" className="btn small terciario" onClick={() => { setError(""); estado("reactivar").catch((e: Error) => setError(e.message)); }}>Reactivar</button>}
      <button type="button" className="btn small terciario peligro" onClick={() => setAbierto("eliminar")}>Eliminar</button>
    </>
  );

  const dialogo = abierto === "baja" ? (
    <Confirmacion titulo={`Dar de baja «${registro.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => estado("baja")} onCancelar={cerrar}>
      No disponible para artículos nuevos.{n > 0 ? ` ${n === 1 ? "El artículo que ya" : `Los ${n} artículos que ya`} ${lo} ${n === 1 ? "tiene" : "tienen"} no ${n === 1 ? "cambia" : "cambian"}.` : ""}
    </Confirmacion>
  ) : abierto === "unificar" ? (
    <Confirmacion titulo={`Unificar «${registro.nombre}» con ${otro}`} textoAceptar="Unificar" onAceptar={unificar} onCancelar={cerrar}>
      <span className="campo">
        <label htmlFor="mm_destino">{que === "marca" ? "Marca" : "Fabricante"} que se conserva</label>
        <select id="mm_destino" value={destino} onChange={(e) => setDestino(e.target.value)}>
          <option value="">{que === "marca" ? "Selecciona marca" : "Selecciona fabricante"}</option>
          {otros.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
        </select>
      </span>
      {n > 0 ? `${articulos} ${n === 1 ? "pasa" : "pasan"} a ${ella}. ` : ""}«{registro.nombre}» se elimina y se conserva como sinónimo.
    </Confirmacion>
  ) : abierto === "eliminar" ? (
    uso ? (
      <Confirmacion titulo={`No se puede eliminar «${registro.nombre}»`} onCancelar={cerrar}>
        {uso} Unifíca{lo} con {otro} o da{lo} de baja.
      </Confirmacion>
    ) : (
      <Confirmacion titulo={`Eliminar «${registro.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={cerrar}>
        Sin artículos asignados: se elimina definitivamente.
      </Confirmacion>
    )
  ) : null;

  return { botones, dialogo };
}

/** Artículos de una marca (con su fabricante) o de un fabricante (con su marca). */
export function ArticulosDeMarca({ que, id }: { que: "marca" | "fabricante"; id: string }) {
  const [uso, setUso] = useState<UsoMarca | null>(null);
  const [error, setError] = useState("");
  const ir = useIr();
  const cargar = useCallback(() => {
    api.get<UsoMarca>(`/${que === "marca" ? "marcas" : "fabricantes"}/${id}/articulos`).then((u) => setUso(u ?? { total: 0, articulos: [] })).catch((e: Error) => setError(e.message));
  }, [que, id]);
  useEffect(cargar, [cargar]);

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!uso) return <p className="vacio-ficha">Cargando…</p>;
  if (uso.total === 0) return <p className="vacio-ficha">Sin artículos.</p>;
  const otra = que === "marca" ? "Fabricante" : "Marca";
  return (
    <>
      <table className="tabla-ficha" aria-label={que === "marca" ? "Artículos de la marca" : "Artículos del fabricante"}>
        <thead><tr><th>Código</th><th>Artículo</th><th>Familia</th><th>{otra}</th></tr></thead>
        <tbody>
          {uso.articulos.map((a) => (
            <tr key={a.id}>
              <td className="mono" data-titulo="Código">{a.codigo ?? "—"}</td>
              <td data-titulo="Artículo">
                {ir ? <button type="button" className="enlace" onClick={() => ir(`/productos/${a.id}`)}>{a.nombre}</button> : a.nombre}
                {!a.activo && <span className="pill err marca-baja">De baja</span>}
              </td>
              <td data-titulo="Familia">{a.familia ?? "—"}</td>
              <td data-titulo={otra}>{(que === "marca" ? a.fabricante : a.marca) ?? "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {uso.total > uso.articulos.length && <p className="nota-campo">{uso.articulos.length} de {uso.total} artículos.</p>}
    </>
  );
}
