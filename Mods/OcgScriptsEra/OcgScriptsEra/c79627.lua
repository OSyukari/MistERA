--ヴァルモニカ・エッセルフレッチャー / Vaalmonica Esserfreccia
local s,id,o=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_COUNTER+CATEGORY_RECOVER+CATEGORY_TODECK+CATEGORY_DAMAGE+CATEGORY_ATKCHANGE+CATEGORY_DEFCHANGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
s.mentioned_counter={
	[0x6a]=true,
}
function s.ctfilter(c)
	return c:IsFaceup() and c:IsCanAddCounter(0x6a,1)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_PZONE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,1,0,0x6a)
end
function s.rescount(tp)
	local g=Duel.GetMatchingGroup(aux.AND(Card.IsFaceup,Card.IsSetCard),tp,LOCATION_ONFIELD,0,nil,SET_VAALMONICA)
	local ct=0
	for tc in aux.Next(g) do
		ct=ct+tc:GetCounter(0x6a)
	end
	return ct
end
function s.selfilter(c)
	return c:IsFaceup() and c:IsCode(23093373,1340142,59643)
end
function s.srcCard(e,tp)
	local c=e:GetHandler()
	if c and c:GetOriginalCode()==id then return c end
	return Duel.GetFirstMatchingCard(Card.IsOriginalCodeRule,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil,id) or c
end
function s.activate(e,tp,eg,ep,ev,re,r,rp,op)
	local cg=Duel.GetMatchingGroup(s.ctfilter,tp,LOCATION_PZONE,0,nil)
	if #cg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_COUNTER)
		local tc=cg:Select(tp,1,1,nil):GetFirst()
		if tc then
			tc:AddCounter(0x6a,1)
			if tc:GetCounter(0x6a)==3 then
				Duel.RaiseEvent(tc,EVENT_CUSTOM+39210885,e,0,tp,tp,0)
			end
		end
	end
	if op==nil then
		op=aux.SelectFromOptions(tp,{true,aux.Stringid(id,1)},{true,aux.Stringid(id,2)})
	end
	local ct=s.rescount(tp)
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if op==1 then
		Duel.Recover(tp,500,REASON_EFFECT)
		local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
		if #hg>0 then
			Duel.ConfirmCards(tp,hg)
			if ct>=6 then
				Duel.Hint(HINT_SELECTMSG,1-tp,HINTMSG_TODECK)
				local sg=hg:Select(1-tp,1,1,nil)
				if #sg>0 then
					Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
				end
			end
			Duel.ShuffleHand(1-tp)
		end
		if sel and ct>=10 and Era.IsFemaleOpponentDuelist(tp) then
			Era.Trigger(s.srcCard(e,tp),"angel_arrow",sel,ct,nil,tp)
		end
	else
		Duel.Damage(tp,500,REASON_EFFECT)
		local mg=Duel.GetMatchingGroup(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
		if #mg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
			local tc=mg:Select(tp,1,1,nil):GetFirst()
			if tc then
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_SET_ATTACK_FINAL)
				e1:SetValue(0)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
				tc:RegisterEffect(e1)
				local e2=e1:Clone()
				e2:SetCode(EFFECT_SET_DEFENSE_FINAL)
				tc:RegisterEffect(e2)
				local e3=Effect.CreateEffect(e:GetHandler())
				e3:SetType(EFFECT_TYPE_SINGLE)
				e3:SetCode(EFFECT_ERA_AROUSED)
				e3:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
				tc:RegisterEffect(e3)
				local e4=e3:Clone()
				e4:SetCode(EFFECT_ERA_TOUCH)
				tc:RegisterEffect(e4)
				if sel and Era.IsFemale(tc) then
					local trig=tc:IsCode(23093373,1340142,59643) and "devil_arrow_self" or "devil_arrow_other"
					Era.Trigger(s.srcCard(e,tp),trig,tc,ct,nil,tp)
				end
			end
		end
	end
end
