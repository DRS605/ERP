import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { etiquetaMedio, etiquetaUso, type FormaPago } from "../lib/formasPago";
import { FichaFormaPago } from "./FichaFormaPago";

/** Ficha abierta: la forma (null = alta) y un número de apertura para montarla de nuevo cada vez. */
interface FichaAbierta {
  forma: FormaPago | null;
  apertura: number;
}

type FiltroUso = "todas" | "cobros" | "pagos";

const FILTROS: { valor: FiltroUso; etiqueta: string }[] = [
  { valor: "todas", etiqueta: "Todas" },
  { valor: "cobros", etiqueta: "De cobro" },
  { valor: "pagos", etiqueta: "De pago" },
];

const valePara = (f: FormaPago, filtro: FiltroUso) => (filtro === "cobros" ? f.uso !== "Pagos" : filtro === "pagos" ? f.uso !== "Cobros" : true);

/** El código que tomará una forma nueva sin código: el siguiente a los numéricos (como hace la API). */
export function siguienteCodigo(formas: FormaPago[]): string {
  const maximo = formas.reduce((m, f) => (/^\d+$/.test(f.codigo ?? "") ? Math.max(m, Number(f.codigo)) : m), 0);
  return String(maximo + 1).padStart(2, "0");
}

export function FormasPago() {
  const toast = useToast();
  const [formas, setFormas] = useState<FormaPago[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [filtro, setFiltro] = useState<FiltroUso>("todas");
  const [verInactivas, setVerInactivas] = useState(false);
  const [ficha, setFicha] = useState<FichaAbierta | null>(null);

  // Siempre con las inactivas: su código sigue ocupado y el siguiente se calcula con todas.
  const cargar = useCallback(() => {
    api.get<FormaPago[]>("/formas-pago?inactivas=true").then(setFormas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const visibles = useMemo(() => (formas ?? []).filter((f) => verInactivas || f.activo), [formas, verInactivas]);
  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return visibles
      .filter((f) => valePara(f, filtro))
      .filter((f) => !q || [f.codigo, f.nombre, etiquetaMedio(f.medio), f.resumenPlazos].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [visibles, filtro, busqueda]);
  const inactivas = (formas ?? []).filter((f) => !f.activo).length;

  const abrir = (forma: FormaPago | null) => setFicha((f) => ({ forma, apertura: (f?.apertura ?? 0) + 1 }));

  const columnas: Columna<FormaPago>[] = [
    { clave: "codigo", titulo: "Código", render: (f) => <span className="mono">{f.codigo || "—"}</span> },
    {
      clave: "nombre",
      titulo: "Nombre",
      render: (f) => (
        <>
          <strong>{f.nombre}</strong>
          {!f.activo && <span className="pill err marca-baja">Inactiva</span>}
        </>
      ),
    },
    { clave: "medio", titulo: "Medio", render: (f) => etiquetaMedio(f.medio) },
    { clave: "uso", titulo: "Uso", render: (f) => <span className="pill">{etiquetaUso(f.uso)}</span> },
    { clave: "plazos", titulo: "Vencimientos", render: (f) => f.resumenPlazos },
    { clave: "auto", titulo: "Al emitir", render: (f) => (f.registrarPagoAutomatico ? <span className="pill ok">Se da por cobrado o pagado</span> : "—") },
  ];

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Formas de pago</h1>
        <div className="acciones-lista">
          <div className="segmentado" role="group" aria-label="Uso">
            {FILTROS.map((x) => (
              <button key={x.valor} type="button" className={filtro === x.valor ? "activo" : ""} aria-pressed={filtro === x.valor} onClick={() => setFiltro(x.valor)}>
                {x.etiqueta} <span className="cuenta">{visibles.filter((f) => valePara(f, x.valor)).length}</span>
              </button>
            ))}
          </div>
          <input className="buscador" type="search" aria-label="Buscar formas de pago" placeholder="Buscar por código, nombre o medio" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
          {inactivas > 0 && (
            <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas} onClick={() => setVerInactivas((v) => !v)}>
              {verInactivas ? "Mostrando inactivas" : "Incluir inactivas"} <span className="cuenta">{inactivas}</span>
            </button>
          )}
          <button className="btn small" onClick={() => abrir(null)}>+ Nueva forma de pago</button>
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {formas === null && !error && <p className="muted">Cargando…</p>}

      {formas && (
        <div className="tarjeta-lista">
          <DataTable
            columnas={columnas}
            filas={filtradas}
            claveFila={(f) => f.id}
            onFila={abrir}
            vacio={busqueda || filtro !== "todas" ? "Ninguna coincide con la búsqueda." : "Aún no hay formas de pago. Crea la primera."}
          />
        </div>
      )}

      {ficha && (
        <FichaFormaPago
          key={ficha.apertura}
          forma={ficha.forma}
          siguienteCodigo={siguienteCodigo(formas ?? [])}
          onCerrar={() => setFicha(null)}
          onGuardado={(_, mensaje) => {
            setFicha(null);
            toast(mensaje, "ok");
            cargar();
          }}
        />
      )}
    </div>
  );
}
