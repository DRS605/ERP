import type { ConclusionConcurso, ConcursoCliente } from "../lib/tipos";
import { Campo } from "./Ficha";

/** El concurso de un cliente mientras se escribe. */
export interface ConcursoEscrito {
  fechaAuto: string;
  fechaPublicacion: string;
  juzgado: string;
  procedimiento: string;
  administrador: string;
  administradorEmail: string;
  fechaConclusion: string;
  conclusion: ConclusionConcurso;
}

const CONCLUSIONES: { valor: ConclusionConcurso; nombre: string }[] = [
  { valor: "Otra", nombre: "Liquidación, convenio cumplido o falta de bienes" },
  { valor: "Revocado", nombre: "Se ha revocado el auto" },
  { valor: "Pagado", nombre: "Se ha pagado a todos los acreedores" },
  { valor: "Desistimiento", nombre: "Los acreedores han desistido" },
];

const nuevo: ConcursoEscrito = { fechaAuto: "", fechaPublicacion: "", juzgado: "", procedimiento: "", administrador: "", administradorEmail: "", fechaConclusion: "", conclusion: "Otra" };

export const concursoEscrito = (c: ConcursoCliente): ConcursoEscrito => ({
  fechaAuto: c.fechaAuto, fechaPublicacion: c.fechaPublicacion, juzgado: c.juzgado ?? "", procedimiento: c.procedimiento ?? "", administrador: c.administrador ?? "",
  administradorEmail: c.administradorEmail ?? "", fechaConclusion: c.fechaConclusion ?? "", conclusion: c.conclusion ?? "Otra",
});

const texto = (v: string) => v.trim() || null;
export const cuerpoConcurso = (c: ConcursoEscrito | null): ConcursoCliente | null => c && {
  fechaAuto: c.fechaAuto, fechaPublicacion: c.fechaPublicacion, juzgado: texto(c.juzgado), procedimiento: texto(c.procedimiento), administrador: texto(c.administrador),
  administradorEmail: texto(c.administradorEmail), fechaConclusion: c.fechaConclusion || null, conclusion: c.fechaConclusion ? c.conclusion : null,
};

/** Qué le falta para guardarse. */
export function revisarConcurso(c: ConcursoEscrito | null): string | null {
  if (!c) return null;
  if (!c.fechaAuto || !c.fechaPublicacion) return "Del concurso hacen falta la fecha del auto y la de su publicación en el BOE.";
  return c.fechaPublicacion < c.fechaAuto ? "El concurso no puede haberse publicado antes que el auto que lo declara." : null;
}

/** Los datos del concurso de un cliente, dentro de una rejilla. De la publicación depende hasta cuándo se recupera el IVA de lo que deja a deber. */
export function CamposConcurso({ valor: c, onCambio }: { valor: ConcursoEscrito | null; onCambio: (c: ConcursoEscrito | null) => void }) {
  const poner = (cambio: Partial<ConcursoEscrito>) => c && onCambio({ ...c, ...cambio });
  return (
    <>
      <div className="campo ancho-6">
        <label className="casilla" htmlFor="c_concurso">
          <input id="c_concurso" type="checkbox" checked={!!c} onChange={(e) => onCambio(e.target.checked ? nuevo : null)} />
          Está o ha estado en concurso
        </label>
      </div>
      {c && (
        <>
          <Campo etiqueta="Fecha del auto" id="c_conc_auto" obligatorio><input id="c_conc_auto" type="date" value={c.fechaAuto} onChange={(e) => poner({ fechaAuto: e.target.value })} /></Campo>
          <Campo etiqueta="Publicado en el BOE" id="c_conc_boe" obligatorio><input id="c_conc_boe" type="date" value={c.fechaPublicacion} onChange={(e) => poner({ fechaPublicacion: e.target.value })} /></Campo>
          <Campo etiqueta="Procedimiento" id="c_conc_proc"><input id="c_conc_proc" className="mono" maxLength={150} value={c.procedimiento} onChange={(e) => poner({ procedimiento: e.target.value })} /></Campo>
          <Campo etiqueta="Juzgado" id="c_conc_juzgado" ancho={6}><input id="c_conc_juzgado" maxLength={150} value={c.juzgado} onChange={(e) => poner({ juzgado: e.target.value })} /></Campo>
          <Campo etiqueta="Administrador concursal" id="c_conc_admin" ancho={3}><input id="c_conc_admin" maxLength={150} value={c.administrador} onChange={(e) => poner({ administrador: e.target.value })} /></Campo>
          <Campo etiqueta="Su email" id="c_conc_email" ancho={3}><input id="c_conc_email" type="email" maxLength={150} value={c.administradorEmail} onChange={(e) => poner({ administradorEmail: e.target.value })} /></Campo>
          <Campo etiqueta="Concluido el" id="c_conc_fin"><input id="c_conc_fin" type="date" value={c.fechaConclusion} onChange={(e) => poner({ fechaConclusion: e.target.value })} /></Campo>
          {c.fechaConclusion && (
            <Campo etiqueta="Por qué se ha concluido" id="c_conc_causa" ancho={4}>
              <select id="c_conc_causa" value={c.conclusion} onChange={(e) => poner({ conclusion: e.target.value as ConclusionConcurso })}>{CONCLUSIONES.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}</select>
            </Campo>
          )}
        </>
      )}
    </>
  );
}
