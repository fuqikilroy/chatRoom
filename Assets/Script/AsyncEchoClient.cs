using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Net.Sockets;
using UnityEngine.UI;
using System.Threading.Tasks;

public class AsyncEchoClient : MonoBehaviour
{

    //UGUI
    public Button connButton;
    public Button sendButton;
    public Button disconnButton;
    public InputField inputField;
    public Text echoText;

    const int readBuffLen = 5; //模拟拆包问题
    //const int readBuffLen = 1024;

    //定义套接字
    Socket socket;
    // TcpClient tcpClient;
    // NetworkStream netStream;
    void Start()
    {
        sendButton.interactable = false;
        disconnButton.interactable = false;

    }

    //点击连接按钮
    public async void Connect()
    {

        connButton.interactable = false;
        //Connect
        socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync("127.0.0.1", 8888);

            Debug.Log("Connected");
            // tcpClient = new TcpClient("127.0.0.1", 8888);
            // netStream = tcpClient.GetStream();

            sendButton.interactable = true;
            disconnButton.interactable = true;
        }
        catch (System.Exception e)
        {
            Debug.Log(e.Message);
            connButton.interactable = true;
        }



    }

    //点击发送按钮
    public async void Send()
    {
        //sendButton.interactable = false;

        //Send
        string sendStr = inputField.text;
        byte[] sendBytes = System.Text.Encoding.Default.GetBytes(sendStr);

        //int received = 0;

        try
        {

            //await netStream.WriteAsync(sendBytes, 0, sendBytes.Length);
            await socket.SendAsync(new System.ArraySegment<byte>(sendBytes), SocketFlags.None);

            byte[] readBuff = new byte[readBuffLen];

            int received = await socket.ReceiveAsync(new System.ArraySegment<byte>(readBuff), SocketFlags.None);

            while (received == readBuffLen)
            {
                string recvStr = System.Text.Encoding.UTF8.GetString(readBuff, 0, received);
                echoText.text = echoText.text + "\n" + recvStr;
                received = await socket.ReceiveAsync(new System.ArraySegment<byte>(readBuff), SocketFlags.None);
            }
            if (received > 0)
            {
                string recvStr = System.Text.Encoding.UTF8.GetString(readBuff, 0, received);
                echoText.text = echoText.text + "\n" + recvStr;
            }

        }
        catch (System.Exception e)
        {
            Debug.Log(e.Message);
        }

        //sendButton.interactable = true;
    }

    //点击断开按钮
    public void Disconnect()
    {
        // disconnButton.interactable = false;
        sendButton.interactable = false;

        // netStream.Close();
        // tcpClient.Close();
        socket.Shutdown(SocketShutdown.Both);
        socket.Close();

        disconnButton.interactable = false;
        connButton.interactable = true;

    }
}
