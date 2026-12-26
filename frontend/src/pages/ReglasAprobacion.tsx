import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { CUALQUIERA, nombreDePaso, useAprobadores, type ReglaAprobacion } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { FichaReglaAprobacion } from "./FichaReglaAprobacion";

/** Desde qué importe necesita aprobación cada documento y quién la da. Cada regla se abre a página completa (/reglas-aprobacion/{id}). */
export function ReglasAprobacion() {
  const toast = useToast();
  const [reglas, setReglas] = useState<ReglaAprobacion[] | null>(null);
  const [error, setError] = useState("");
  const aprobadores = useAprobadores(true);
  const leer = useCallback(() => api.get<ReglaAprobacion[]>("/aprobaciones/reglas").then((l) => { setReglas(Array.isArray(l) ? l : []); setError(""); }).catch((e: Error) => setError(e.message)), []);
  useEffect(() => void leer(), [leer]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<ReglaAprobacion>(reglas, { cargar: () => Promise.reject(new Error("La regla no existe.")), alFallar: (m) => toast(m, "err") });
  const nombres = useMemo(() => new Map(aprobadores.map((a) => [a.id, a.nombre])), [aprobadores]);

  const columnas: Columna<ReglaAprobacion>[] = [
    { clave: "documento", titulo: "Documento", filtro: "opciones", valor: (r) => r.tipoNombre, render: (r) => <strong>{r.tipoNombre}</strong> },
    { clave: "centro", titulo: "Centro de coste", valor: (r) => r.centroCoste ?? "", render: (r) => (r.centroCosteId ? r.centroCoste ?? "Centro eliminado" : "Todos") },
    { clave: "desde", titulo: "Importe desde", numerica: true, valor: (r) => r.umbralImporte, render: (r) => eur(r.umbralImporte) },
    {
      clave: "niveles", titulo: "Firmas", minimo: 320, valor: (r) => r.niveles.map((n, i) => nombreDePaso({ nivel: i + 1, nombre: n.nombre })).join(", "),
      render: (r) => r.niveles.map((n, i) => (
        <div key={i}>{nombreDePaso({ nivel: i + 1, nombre: n.nombre })}{r.niveles.length > 1 && ` · desde ${eur(n.desde)}`}<span className="dato-menor">{n.aprobadores.map((a) => nombres.get(a)).filter(Boolean).join(", ") || CUALQUIERA}</span></div>
      )),
    },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => (r.activa ? "Activa" : "Inactiva"), render: (r) => <span className={`pill ${r.activa ? "ok" : ""}`}>{r.activa ? "Activa" : "Inactiva"}</span> },
  ];
  const tabla = useTabla(columnas, reglas ?? []);
  return (
    <>
      <RutaFicha base="/reglas-aprobacion" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaReglaAprobacion key={ficha.apertura} regla={ficha.registro} reglas={reglas ?? []} aprobadores={aprobadores} onCerrar={cerrar} onHecho={(mensaje) => { cerrar(); toast(mensaje, "ok"); void leer(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Reglas de aprobación</h1>
            <div className="acciones-lista"><button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva regla</button></div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {reglas === null && !error && <p className="muted">Cargando…</p>}
          {reglas && <div className="tarjeta-lista"><DataTable tabla={tabla} nombres={["regla", "reglas"]} exportarComo="reglas-aprobacion" claveFila={(r) => r.id} onFila={(r) => abrir(r)} vacio="Sin reglas de aprobación." /></div>}
        </div>
      )}
    </>
  );
}
