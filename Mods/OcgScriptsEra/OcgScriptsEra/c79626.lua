--ヴァルモニカ・チェリモニア / Vaalmonica Cerimonia
local s,id,o=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_COUNTER+CATEGORY_RECOVER+CATEGORY_ATKCHANGE+CATEGORY_DAMAGE+CATEGORY_DECKDES)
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
	if op==1 then
		Duel.Recover(tp,500,REASON_EFFECT)
		local mg=Duel.GetMatchingGroup(aux.AND(Card.IsFaceup,Card.IsSetCard),tp,LOCATION_MZONE,0,nil,SET_VAALMONICA)
		if #mg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
			local mc=mg:Select(tp,1,1,nil):GetFirst()
			if mc and ct>0 then
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_UPDATE_ATTACK)
				e1:SetValue(ct*200)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				mc:RegisterEffect(e1)
			end
		end
	else
		Duel.Damage(tp,500,REASON_EFFECT)
		local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
		if sel then
			Era.Trigger(s.srcCard(e,tp),"breast",sel,ct,nil,tp)
		end
		if Duel.IsPlayerCanDiscardDeck(tp,3) and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
			Duel.DiscardDeck(tp,3,REASON_EFFECT)
		end
	end
end
