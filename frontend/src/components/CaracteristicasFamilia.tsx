import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { conUnidad, heredadasDe, nombreTipo, resumen, type Caracteristica, type CaracteristicaDeFamilia } from "../lib/caracteristicas";
import type { Familia } from "../lib/familias";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  /** La familia de la que cuelga, elegida en la ficha. */
  padreId: string;
  familias: Familia[];
  propias: CaracteristicaDeFamilia[];
  onPropias: (lista: CaracteristicaDeFamilia[]) => void;
  puedeEditar: boolean;
}

/**
 * Las características que llevan los artículos de una familia, en el orden en que salen en su ficha: primero las que hereda y
 * después las suyas. En una heredada puede cambiar si es obligatoria.
 */
export function CaracteristicasFamilia({ padreId, familias, propias, onPropias, puedeEditar }: Props) {
  const [maestro, setMaestro] = useState<Caracteristica[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    api.get<Caracteristica[]>("/caracteristicas").then((l) => setMaestro(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message));
  }, []);
  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!maestro) return <p className="vacio-ficha">Cargando…</p>;

  const heredadas = heredadasDe(padreId, familias);
  const suyas = propias.filter((p) => !heredadas.some((h) => h.caracteristicaId === p.caracteristicaId));
  const obligatoria = (id: string) => propias.find((p) => p.caracteristicaId === id)?.obligatoria ?? heredadas.find((h) => h.caracteristicaId === id)?.obligatoria ?? false;
  const libres = maestro.filter((c) => c.activa && !propias.some((p) => p.caracteristicaId === c.id) && !heredadas.some((h) => h.caracteristicaId === c.id));

  function marcar(id: string, valor: boolean) {
    const heredada = heredadas.find((h) => h.caracteristicaId === id);
    const sin = propias.filter((p) => p.caracteristicaId !== id);
    if (heredada) onPropias(heredada.obligatoria === valor ? sin : [...sin, { caracteristicaId: id, obligatoria: valor }]);
    else onPropias(propias.map((p) => (p.caracteristicaId === id ? { ...p, obligatoria: valor } : p)));
  }
  function mover(i: number, a: number) {
    const lista = [...suyas];
    lista.splice(a, 0, ...lista.splice(i, 1));
    onPropias([...lista, ...propias.filter((p) => !suyas.includes(p))]);
  }

  const filas = [
    ...heredadas.map((h) => ({ id: h.caracteristicaId, de: familias.find((f) => f.id === h.familiaId)?.nombre ?? "", i: -1 })),
    ...suyas.map((p, i) => ({ id: p.caracteristicaId, de: "", i })),
  ];

  return (
    <>
      {filas.length === 0 ? <p className="vacio-ficha">Sus artículos no llevan ninguna.</p> : (
        <table className="tabla-ficha" aria-label="Características de la familia">
          <thead><tr><th>Característica</th><th>Tipo</th><th>Valores</th><th>Obligatoria</th>{puedeEditar && suyas.length > 0 && <th aria-label="Acciones" />}</tr></thead>
          <tbody>
            {filas.map(({ id, de, i }) => {
              const c = maestro.find((x) => x.id === id);
              const nombre = c?.nombre ?? "…";
              return (
                <tr key={id}>
                  <td data-titulo="Característica">
                    <strong>{nombre}</strong>
                    {de && <span className="nota-campo"> de {de}</span>}
                    {c && !c.activa && <span className="pill err marca-baja">De baja</span>}
                  </td>
                  <td data-titulo="Tipo">{c && nombreTipo(c.tipo)}</td>
                  <td data-titulo="Valores"><span className="texto-largo">{c && resumen(c)}</span></td>
                  <td data-titulo="Obligatoria">
                    <input type="checkbox" aria-label={`${nombre} obligatoria`} checked={obligatoria(id)} disabled={!puedeEditar} style={{ width: "auto", minHeight: 0 }}
                      onChange={(e) => marcar(id, e.target.checked)} />
                  </td>
                  {puedeEditar && suyas.length > 0 && (
                    <td className="acciones-fila">
                      {i >= 0 && (
                        <>
                          <button type="button" className="btn small ghost" aria-label={`Subir ${nombre}`} disabled={i === 0} onClick={() => mover(i, i - 1)}>↑</button>
                          <button type="button" className="btn small ghost" aria-label={`Bajar ${nombre}`} disabled={i === suyas.length - 1} onClick={() => mover(i, i + 1)}>↓</button>
                          <button type="button" className="btn small ghost" aria-label={`Quitar ${nombre}`} onClick={() => onPropias(propias.filter((p) => p.caracteristicaId !== id))}>Quitar</button>
                        </>
                      )}
                    </td>
                  )}
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
      {puedeEditar && libres.length > 0 && (
        <div className="rejilla" style={{ marginTop: 14 }}>
          <Campo etiqueta="Añadir característica" id="fa_car_nueva" ancho={3}>
            <SelectorMaestro id="fa_car_nueva" valor="" opciones={libres.map((c) => ({ id: c.id, nombre: conUnidad(c) }))} vacioTexto="Elige una"
              onCambio={(v) => v && onPropias([...propias, { caracteristicaId: v, obligatoria: false }])} />
          </Campo>
        </div>
      )}
      {puedeEditar && maestro.length === 0 && <p className="nota-campo">Se dan de alta en Artículos, Características.</p>}
      <p className="nota-campo" style={{ marginTop: 14 }}>Las llevan también los artículos de sus subfamilias. Un artículo sin una obligatoria no se puede guardar.</p>
    </>
  );
}
