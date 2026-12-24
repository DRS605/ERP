import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { anioActual } from "../lib/hoy";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

type TipoDocumento = "Factura" | "Ticket" | "Rectificativa" | "Presupuesto" | "PedidoCompra" | "AlbaranCompra" | "PedidoVenta" | "AlbaranVenta" | "DevolucionVenta" | "ReclamacionVenta"
  | "ReciboCompensacion" | "Autofactura";
const TIPOS: { valor: TipoDocumento; etiqueta: string }[] = [
  { valor: "Factura", etiqueta: "Factura" },
  { valor: "Rectificativa", etiqueta: "Factura rectificativa" },
  { valor: "Ticket", etiqueta: "Ticket (TPV)" },
  { valor: "Presupuesto", etiqueta: "Presupuesto" },
  { valor: "PedidoVenta", etiqueta: "Pedido de venta" },
  { valor: "AlbaranVenta", etiqueta: "Albarán de venta" },
  { valor: "DevolucionVenta", etiqueta: "Devolución de venta" },
  { valor: "ReclamacionVenta", etiqueta: "Reclamación de cliente" },
  { valor: "PedidoCompra", etiqueta: "Pedido de compra" },
  { valor: "AlbaranCompra", etiqueta: "Albarán de compra" },
  { valor: "ReciboCompensacion", etiqueta: "Recibo de compensación (REAGP)" },
  { valor: "Autofactura", etiqueta: "Autofactura (facturación por el destinatario)" },
];

interface Serie {
  id: string;
  tipoDocumento: TipoDocumento;
  ejercicio: number;
  prefijo: string;
  siguienteNumero: number;
}

interface Form {
  tipoDocumento: TipoDocumento;
  ejercicio: string;
  prefijo: string;
}

export function Series() {
  const toast = useToast();
  const [series, setSeries] = useState<Serie[] | null>(null);
  const [error, setError] = useState("");
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>({ tipoDocumento: "Factura", ejercicio: String(anioActual()), prefijo: "" });

  const cargar = useCallback(() => {
    api.get<Serie[]>("/series").then(setSeries).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm({ tipoDocumento: "Factura", ejercicio: String(anioActual()), prefijo: "" });
    setAbierto(true);
  }
  async function guardar() {
    await api.post("/series", {
      tipoDocumento: form.tipoDocumento,
      ejercicio: Number(form.ejercicio) || anioActual(),
      prefijo: form.prefijo.trim(),
    });
    setAbierto(false);
    toast("Serie creada.", "ok");
    cargar();
  }

  const etiqueta = (t: TipoDocumento) => TIPOS.find((x) => x.valor === t)?.etiqueta ?? t;

  const columnas: Columna<Serie>[] = [
    { clave: "tipo", titulo: "Tipo de documento", filtro: "opciones", render: (s) => <strong>{etiqueta(s.tipoDocumento)}</strong> },
    { clave: "ej", titulo: "Ejercicio", numerica: true, render: (s) => s.ejercicio },
    { clave: "prefijo", titulo: "Prefijo", render: (s) => <span className="mono">{s.prefijo || "—"}</span> },
    { clave: "sig", titulo: "Siguiente nº", numerica: true, render: (s) => s.siguienteNumero },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Series y numeración</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nueva serie</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {series === null && !error && <p className="muted">Cargando…</p>}

      {series && (
        <div className="tarjeta-lista">
          <DataTable nombres={["serie", "series"]} columnas={columnas} filas={series} claveFila={(s) => s.id} vacio="Aún no hay series. Crea una por tipo de documento y ejercicio." />
        </div>
      )}

      {abierto && (
        <Modal titulo="Nueva serie" onGuardar={guardar} onCerrar={() => setAbierto(false)} textoGuardar="Crear">
          <label htmlFor="se_tipo">Tipo de documento</label>
          <select id="se_tipo" value={form.tipoDocumento} onChange={(e) => setForm({ ...form, tipoDocumento: e.target.value as TipoDocumento })}>
            {TIPOS.map((t) => (
              <option key={t.valor} value={t.valor}>{t.etiqueta}</option>
            ))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="se_ej">Ejercicio</label>
              <input id="se_ej" type="number" value={form.ejercicio} onChange={(e) => setForm({ ...form, ejercicio: e.target.value })} />
            </div>
            <div>
              <label htmlFor="se_prefijo">Prefijo</label>
              <input id="se_prefijo" value={form.prefijo} onChange={(e) => setForm({ ...form, prefijo: e.target.value })} />
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}
