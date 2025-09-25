using UnityEngine;
using UnityEngine.UI;

using System.Net.Sockets;
using System.Threading.Tasks;

using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading;
using UnityEngine.Profiling;
using UnityEngine.Windows;

public class FinalAsyncEchoClient : MonoBehaviour
{

    //UGUI
    public Button connButton;
    public Button sendButton;
    public Button disconnButton;
    public InputField inputField;
    /*******************************************************************名字输入*/
    public InputField nameInputField;
    public Text echoText;

    //Task<int> receiveTask = null;

    //接收和发送缓冲区
    const int BUFF_LEN = 10; //模拟拆包问题，将缓冲区设置得小一些
                             //const int READ_BUFF_LEN = 1024;

    // 接收缓冲区足够，处理粘包的参数
    ByteArray readBuff = new ByteArray(BUFF_LEN);

    // 缓冲区不够，处理拆包的参数
    int curBodyLen = 0;
    int curReadBodyLen = 0;
    string bodyString = "";


    string echoString = ""; // 用于显示的消息
                            //string nameString = ""; // 用于显示名字********************************************************

    // 随机数，用于模拟丢包
    static System.Random rand = new System.Random(123);

    const double LOSS_RATE = 0.1;

    const int MAX_RETRIES = 5;

    // 发送缓冲区队列
    Queue<ByteArray> writeQueue = new Queue<ByteArray>();
    static AutoResetEvent writeQueueReadyEvent = new AutoResetEvent(false);

    static AutoResetEvent respRecievedEvent = new AutoResetEvent(false);


    //定义套接字
    Socket socket;

    static bool simulateLoss(double lossRate)
    {
        if (rand.NextDouble() < lossRate)
        {
            Debug.Log("Drop packet");
            return false;
        }
        return true;
    }






    void Start()
    {
        sendButton.interactable = false;
        disconnButton.interactable = false;
        connButton.interactable = false;
        inputField.interactable = false;
        nameInputField.interactable = true;

    }

    void Update()
    {
        //echoText.text = nameString + "\n" + echoString;
        echoText.text = echoString;
        UIUpdate();
    }


    //解析带有长度的信息的消息
    void OnReceiveData()
    {

        if (readBuff.length == 0)
        {
            // 数据已经接收完毕
            return;
        }

        Debug.Log("[Recv 1] 缓冲区中数据长度=" + readBuff.length);
        Debug.Log("[Recv 2] 缓冲区内容=" + readBuff.debug());

        if (curReadBodyLen >= curBodyLen)
        {

            if (readBuff.length < 2)
            {
                //缓冲区中的数据的长度信息不完整，长度至少两个字节
                return;
            }

            //解析长度
            //利用小端的方式计算消息体的长度
            Int16 bodyLength = (short)((readBuff.bytes[readBuff.readIdx + 1] << 8) | readBuff.bytes[readBuff.readIdx]);

            curBodyLen = bodyLength;
            curReadBodyLen = 0;
            readBuff.readIdx += 2;

        }

        // 从缓冲区中读取数据
        int curLeftBodyLen = curBodyLen - curReadBodyLen;
        int curReadLen = 0;
        if (readBuff.length >= curLeftBodyLen)
        {
            curReadLen = curLeftBodyLen;
        }
        else
        {
            curReadLen = readBuff.length;
        }

        byte[] body = new byte[curReadLen];
        //Array.Copy(readBuff.bytes, readBuff.readIdx + 2, body, 0, curReadLen);
        readBuff.read(body, 0, curReadLen);

        bodyString += System.Text.Encoding.UTF8.GetString(body);
        curReadBodyLen += curReadLen;

        if (curBodyLen == curReadBodyLen)
        {
            Debug.Log("[Recv 4] body=" + bodyString);

            ByteArray ba = writeQueue.First();
            string sendStr = System.Text.Encoding.UTF8.GetString(ba.bytes, ba.readIdx + 2, ba.length - 2);

            Debug.Log("sendStr: " + sendStr + "recvStr: " + bodyString);

            if (sendStr == bodyString)
            {
                respRecievedEvent.Set();
            }

            //消息处理
            if (echoString.Length > 0)
            {
                echoString = echoString + "\n" + bodyString;
            }
            else
            {
                echoString = bodyString;
            }
            bodyString = "";
        }

        Debug.Log("[Recv 5] 更新后的缓冲区内容=" + readBuff.debug());

        OnReceiveData();
    }

    async void OnReceive()
    {
        while (true)
        {
            int received = await socket
                                .ReceiveAsync(new System.ArraySegment<byte>(readBuff.bytes, readBuff.writeIdx, readBuff.remain),
                                SocketFlags.None);

            if (received == 0)
            {
                continue;
            }

            Debug.Log("Recived " + received);
            readBuff.writeIdx += received;
            OnReceiveData();
        }
    }


    async void OnSend()
    {
        int retryCount = 0;

        // 建立连接后，在后台持续的发送数据和接收数据
        while (true)
        {
            ByteArray ba = null;

            if (writeQueue.Count == 0)
            {
                await Task.Run(() =>
                {
                    writeQueueReadyEvent.WaitOne(); // 这将阻塞后台线程，但不会阻塞当前 async 方法的调用线程  
                });
            }

            ba = writeQueue.First();

            Debug.Log(ba.debug());

            if (ba != null)
            {
                int sent = 0;

                if (simulateLoss(LOSS_RATE))
                {
                    while (sent < ba.length)
                        sent += await socket
                                        .SendAsync(new System.ArraySegment<byte>(ba.bytes, ba.readIdx + sent, ba.length - sent),
                                        SocketFlags.None);
                }

                bool isReceived = false;

                await Task.Run(() =>
                {
                    isReceived = respRecievedEvent.WaitOne(2000);
                });

                if (isReceived)
                {
                    retryCount = 0;
                    lock (writeQueue)
                    {
                        writeQueue.Dequeue();
                    }
                }
                else
                {
                    ++retryCount;

                }

                if (retryCount > MAX_RETRIES)
                {
                    break;
                }

            }
        }
    }

    //点击连接按钮
    public async void Connect()
    {

        //connButton.interactable = false;
        //Connect
        socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync("127.0.0.1", 8888);

            Debug.Log("Connected");

            sendButton.interactable = true;
            disconnButton.interactable = true;
            inputField.interactable = true;
            nameInputField.interactable = false;

            OnSend();
            OnReceive();
        }
        catch (System.Exception e)
        {
            Debug.Log(e.Message);
            connButton.interactable = true;
        }
    }

    //点击发送按钮
#pragma warning disable CS1998 // 异步方法缺少 "await" 运算符，将以同步方式运行
    public async void Send()
#pragma warning restore CS1998 // 异步方法缺少 "await" 运算符，将以同步方式运行
    {
        //sendButton.interactable = false;

        // 发送数据之前带上发送数据的长度
        string sendStr = nameInputField.text + "（192.168.160.37）:" + inputField.text;
        //*****************************************************************
        //string nameString = nameInputField.text;
        byte[] bodyBytes = System.Text.Encoding.Default.GetBytes(sendStr);

        // 发送数据的长度：两个字节
        Int16 len = (Int16)bodyBytes.Length;
        byte[] lenBytes = BitConverter.GetBytes(len);

        if (!BitConverter.IsLittleEndian)
        {
            //将大端编码修改为小端
            lenBytes.Reverse();
        }

        // 将发送数据长度和发送数据拼接在一起
        byte[] sendBytes = lenBytes.Concat(bodyBytes).ToArray();
        ByteArray ba = new ByteArray(sendBytes);

        //写入发送缓冲区
        lock (writeQueue)
        {
            writeQueue.Enqueue(ba);
        }

        if (writeQueue.Count == 1)
        {
            // 发送队列中有数据
            writeQueueReadyEvent.Set();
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
        inputField.interactable = false;
        //connButton.interactable = true;
        nameInputField.interactable = true;
    }

    public void UIUpdate()
    {
        if (nameInputField.interactable)
        {
            if (nameInputField != null && nameInputField.text.Length > 0)
            {
                connButton.interactable = true;
            }
            else { connButton.interactable = false; }
        }
        else { connButton.interactable = false; }

        if (inputField != null && inputField.text.Length > 0 && UnityEngine.Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Send();
        }
    }
}
