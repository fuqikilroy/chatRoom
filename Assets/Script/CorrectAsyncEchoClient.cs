using UnityEngine;
using UnityEngine.UI;

using System.Net.Sockets;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;

public class CorrectAsyncEchoClient : MonoBehaviour
{

	//UGUI
	public Button connButton;
	public Button sendButton;
	public Button disconnButton;
	public InputField inputField;
	public Text echoText;

	const int READ_BUFF_LEN = 10; //模拟拆包问题，将缓冲区设置得小一些
	//const int READ_BUFF_LEN = 1024;

    // 缓冲区足够，处理粘包的参数
    byte[] readBuff = new byte[READ_BUFF_LEN];
    int readCount = 0;

    // 缓冲区不够，处理拆包的参数
    int curBodyLen = 0;
    int curReadBodyLen = 0;
    string bodyString = "";

    string echoString = ""; // 用于显示的消息


    //定义套接字
	Socket socket;
	
	void Start() {
		sendButton.interactable = false;
		disconnButton.interactable = false;
		
	}

    void Update() {
		echoText.text = echoString;
	}


    //解析带有长度的信息的消息
    void OnReceiveData() {
		Debug.Log("[Recv 1] 缓冲区中数据长度=" + readCount);
        Debug.Log("[Recv 2] 缓冲区内容=" + BitConverter.ToString(readBuff));

		if (curReadBodyLen >= curBodyLen){
			
			if ( readCount < 2) {
				//缓冲区中的数据的长度信息不完整，长度至少两个字节
				return;
			}

			//解析长度
			//利用小端的方式计算消息体的长度
			Int16 bodyLength =(short)((readBuff[1] << 8) | readBuff[0]);
			Debug.Log("[Recv 3] bodyLength=" +bodyLength);

			curBodyLen = bodyLength;
            curReadBodyLen = 0;

            //更新缓冲区，去掉已经读取的数据
			//Copy(sourceArray, sourceIndex, destinationArray, destinationIndex, Length)
			Array.Copy(readBuff, 2, readBuff, 0, READ_BUFF_LEN - 2);
			readCount -= 2;
		}

		// 从缓冲区中读取数据
		int curLeftBodyLen = curBodyLen - curReadBodyLen;
		int curReadLen = 0;
		if (readCount >= curLeftBodyLen) {
			curReadLen = curLeftBodyLen;
		}
		else {
			curReadLen = readCount;
		}

		bodyString += System.Text.Encoding.UTF8.GetString(readBuff, 0, curReadLen);
		curReadBodyLen += curReadLen;

        //更新缓冲区，去掉已经读取的数据
		// Copy(sourceArray, sourceIndex, destinationArray, destinationIndex, Length)
		Array.Copy(readBuff, curReadLen, readBuff, 0, READ_BUFF_LEN - curReadLen);

		if (curBodyLen == curReadBodyLen) {
			Debug.Log("[Recv 4] body=" + bodyString);

			//消息处理
			if (echoString.Length > 0) {
				echoString = echoString + "\n" + bodyString;
			}
			else {
				echoString = bodyString;
			}
			bodyString = "";
		}

		readCount -= curReadLen;

		Debug.Log("[Recv 5] 更新后的缓冲区内容=" + BitConverter.ToString(readBuff));
 
		//OnReceiveData() ;
	}


    //点击连接按钮
	public async void Connect()
	{

		connButton.interactable = false;
		//Connect
		socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
		try {
			await socket.ConnectAsync("127.0.0.1", 8888);

			Debug.Log("Connected");

			sendButton.interactable = true;
			disconnButton.interactable = true;

            // 建立连接后，在后台持续接收数据
            while (true) {
               int received = await socket
                                    .ReceiveAsync(new System.ArraySegment<byte>(readBuff, readCount, READ_BUFF_LEN - readCount), 
                                                  SocketFlags.None);
			    
				if (received == 0) {
					continue;
				}

				Debug.Log("Recived " + received);
                readCount += received;
                OnReceiveData();
            }
		}
		catch (System.Exception e) {
			Debug.Log(e.Message);
			connButton.interactable = true;
		}
		
		
		
	}

    //点击发送按钮
	public async void Send()
	{
		//sendButton.interactable = false;

        // 发送数据之前带上发送数据的长度
		string sendStr = inputField.text;
		byte[] bodyBytes = System.Text.Encoding.Default.GetBytes(sendStr);
		// 发送数据的长度：两个字节
		Int16 len = (Int16)bodyBytes.Length;
		byte[] lenBytes = BitConverter.GetBytes(len);
		// 将发送数据长度和发送数据拼接在一起
		byte[] sendBytes = lenBytes.Concat(bodyBytes).ToArray();



		try {

			await socket.SendAsync(new System.ArraySegment<byte>(sendBytes), SocketFlags.None);
			
		}
		catch (System.Exception e) {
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
