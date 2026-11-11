using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace CapturaTela.Services
{
    /// <summary>
    /// Área de transferência com cuidado de privacidade.
    ///
    /// A cópia automática feita logo após a captura (ainda sem
    /// máscaras) é marcada para NÃO entrar no histórico do Win + V
    /// nem na área de transferência na nuvem. Quando o editor fecha
    /// com alterações, a versão editada substitui essa cópia, desde
    /// que o usuário não tenha copiado outra coisa no meio tempo.
    /// </summary>
    public static class ClipboardHelper
    {
        // Número de sequência da área de transferência logo após a
        // última cópia feita pelo CapturaTela
        private static uint _lastSequence;


        public static bool SetImage(
            BitmapSource image,
            bool excludeFromHistory)
        {
            try
            {
                DataObject data =
                    new DataObject();

                data.SetImage(image);

                if (excludeFromHistory)
                {
                    // Formatos reconhecidos pelo Windows 10/11
                    data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
                    data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
                    data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
                }

                Clipboard.SetDataObject(data, true);

                _lastSequence =
                    GetClipboardSequenceNumber();

                return true;
            }
            catch (ExternalException)
            {
                // Área de transferência ocupada por outro programa
                return false;
            }
        }


        public static bool SetText(
            string text)
        {
            try
            {
                Clipboard.SetText(text);

                _lastSequence =
                    GetClipboardSequenceNumber();

                return true;
            }
            catch (ExternalException)
            {
                return false;
            }
        }


        /// <summary>
        /// A área de transferência ainda contém o que o CapturaTela
        /// copiou por último? (o usuário não copiou mais nada)
        /// </summary>
        public static bool StillHoldsOurContent() =>
            _lastSequence != 0 &&
            GetClipboardSequenceNumber() == _lastSequence;


        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();
    }
}
