import { useState, type ReactNode } from "react";
import type { Proceso } from "../lib/tandas";

/** Lo que dice cada proceso: «Emitiendo las facturas», «12 facturas emitidas»… */
export interface TextosBloque {
  haciendo: string;
  hecho: string;
  /** Qué cuenta la barra. */
  cuenta: string;
  otraVez: string;
  /** Lo que hay que saber si se corta. */
  corte: string;
  faltan: (n: number) => string;
}

/** La cabecera de un proceso en bloque: por dónde va, cómo pararlo y, al terminar, si se ha quedado algo sin hacer. */
export function AvanceBloque<P, R>({ proceso, textos, onParar, onOtraVez, children }: { proceso: Proceso<P, R>; textos: TextosBloque; onParar: () => void; onOtraVez: () => void; children: ReactNode }) {
  const [parando, setParando] = useState(false);
  const sinHacer = proceso.total - proceso.hechos.length;
  return (
    <div>
      <div className="cabecera-lista">
        <h1>{proceso.termina ? textos.hecho : textos.haciendo}</h1>
        <div className="acciones-lista">
          {proceso.termina
            ? <button type="button" className="btn" onClick={onOtraVez}>{textos.otraVez}</button>
            : <button type="button" className="btn secondary" disabled={parando} onClick={() => { setParando(true); onParar(); }}>{parando ? "Parando…" : "Parar"}</button>}
        </div>
      </div>
      {!proceso.termina && (
        <div className="avance" role="status">
          <progress max={proceso.total} value={proceso.hechos.length} aria-label={textos.cuenta} />
          <span>{proceso.hechos.length} de {proceso.total}</span>
        </div>
      )}
      {proceso.corte && <p className="aviso error" role="alert">Se ha cortado: {proceso.corte} {textos.corte}</p>}
      {proceso.termina && !proceso.corte && sinHacer > 0 && <p className="aviso" role="note">Has parado antes de terminar: {textos.faltan(sinHacer)}.</p>}
      {children}
    </div>
  );
}
