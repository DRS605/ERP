import type { ReactNode } from "react";
import type { DocumentoAlmacen } from "../lib/documentosAlmacen";
import { cantidad, fecha } from "../lib/format";
import { loQueNoLlego } from "../lib/traspasos";
import { cantidadCon } from "../lib/unidades";
import { EnlaceLote } from "./EnlaceLote";

type Enlace = (texto: ReactNode, ruta: string) => ReactNode;
const kilos = (n: number) => `${cantidad(n)} kg`;

/** Lo que lleva un traspaso, de dónde a dónde, y qué ha llegado. */
export function LineasTraspaso({ documento: d, enlace }: { documento: DocumentoAlmacen; enlace: Enlace }) {
  // Lo que llega en el momento llega entero: no hace falta decirlo.
  const aparte = !!d.recepcionAparte && d.estado !== "Borrador";
  const [desde, hasta] = [d.lineas.some((l) => l.ubicacion), d.lineas.some((l) => l.ubicacionDestino)];
  const conPeso = d.lineas.some((l) => l.peso);
  const noLlego = d.lineas.some((l) => loQueNoLlego(l).length > 0);
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha" aria-label="Artículos del documento">
        <thead>
          <tr>
            <th>Artículo</th><th>Lote</th>{desde && <th>De</th>}{hasta && <th>A</th>}<th className="num">{aparte ? "Enviado" : "Enviado"}</th>
            {aparte && <th className="num">Recibido</th>}{d.estado === "Enviado" && <th className="num">En camino</th>}{noLlego && <th className="num">No recibido</th>}{conPeso && <th className="num">Peso</th>}
          </tr>
        </thead>
        <tbody>
          {d.lineas.map((l) => (
            <tr key={l.id}>
              <td data-titulo="Artículo">{enlace(l.articulo, `/productos/${l.productoId}?pestana=existencias`)}<span className="dato-menor">{[l.codigo, l.observaciones].filter(Boolean).join(" · ")}</span></td>
              <td data-titulo="Lote"><EnlaceLote codigo={l.lote} loteId={l.loteId} />{l.caducidad && <span className="dato-menor entero">cad. {fecha(l.caducidad)}</span>}</td>
              {desde && <td data-titulo="De" className="mono">{l.ubicacion}</td>}
              {hasta && <td data-titulo="A" className="mono">{l.ubicacionDestino}</td>}
              <td data-titulo={aparte ? "Enviado" : "Enviado"} className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
              {aparte && <td data-titulo="Recibido" className="num">{cantidadCon(l.recibida ?? 0, l.unidad)}</td>}
              {d.estado === "Enviado" && <td data-titulo="En camino" className="num">{l.enCamino ? cantidadCon(l.enCamino, l.unidad) : ""}</td>}
              {noLlego && <td data-titulo="No recibido" className="num">{loQueNoLlego(l).map((x) => <div key={x} className="neg">{x}</div>)}</td>}
              {conPeso && <td data-titulo="Peso" className="num">{l.peso ? kilos(l.peso) : ""}</td>}
            </tr>
          ))}
        </tbody>
        {conPeso && !!d.peso && d.lineas.length > 1 && (
          <tfoot><tr><td colSpan={3 + Number(desde) + Number(hasta) + Number(aparte) + Number(d.estado === "Enviado") + Number(noLlego)}>Peso de la carga</td><td className="num"><strong>{kilos(d.peso)}</strong></td></tr></tfoot>
        )}
      </table>
    </div>
  );
}

/** Cada vez que ha llegado algo, quién lo recibió y dónde se dejó. */
export function RecepcionesTraspaso({ documento: d }: { documento: DocumentoAlmacen }) {
  const linea = new Map(d.lineas.map((l) => [l.id, l]));
  return (
    <>
      {(d.recepciones ?? []).map((r) => (
        <section key={r.id} className="recepcion-traspaso" aria-label={`Recepción ${r.orden}`}>
          <h3 className="seccion-ficha">{fecha(r.fecha)}</h3>
          <p>{[r.persona && `Recibido por ${r.persona}`, r.usuario && `registrado por ${r.usuario}`].filter(Boolean).join("; ")}{r.motivoBaja && <> · Pendiente dado de baja: {r.motivoBaja}</>}</p>
          {r.observaciones && <p className="observaciones-documento">{r.observaciones}</p>}
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label={`Recibido el ${fecha(r.fecha)}`}>
              <thead><tr><th>Artículo</th><th>Lote</th><th className="num">Recibido</th><th>Ubicación</th><th className="num">No recibido</th></tr></thead>
              <tbody>
                {r.lineas.map((x) => {
                  const l = linea.get(x.lineaId);
                  return (
                    <tr key={x.lineaId}>
                      <td data-titulo="Artículo">{l?.articulo}</td>
                      <td data-titulo="Lote"><EnlaceLote codigo={l?.lote ?? null} loteId={l?.loteId ?? null} /></td>
                      <td data-titulo="Recibido" className="num">{x.recibida ? cantidadCon(x.recibida, l?.unidad) : ""}</td>
                      <td data-titulo="Ubicación" className="mono">{x.ubicacion}</td>
                      <td data-titulo="No recibido" className="num">{loQueNoLlego({ ...x, unidad: l?.unidad ?? null }).map((t) => <div key={t} className="neg">{t}</div>)}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </section>
      ))}
    </>
  );
}
