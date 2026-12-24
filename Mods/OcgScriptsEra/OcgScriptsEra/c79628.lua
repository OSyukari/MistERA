--ヴァルモニカ・スッキアーレ / Vaalmonica Succhiare
local s,id,o=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_COUNTER+CATEGORY_RECOVER+CATEGORY_REMOVE+CATEGORY_DAMAGE+CATEGORY_SEARCH+CATEGORY_TOHAND)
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
function s.selfilter(c)
	return c:IsFaceup() and c:IsCode(23093373,59643)
end
function s.thfilter(c)
	return c:IsSetCard(SET_VAALMONICA) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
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
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if op==1 then
		Duel.Recover(tp,500,REASON_EFFECT)
		local rg=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,nil)
		if #rg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
			local sg=rg:Select(tp,1,1,nil)
			Duel.HintSelection(sg)
			Duel.Remove(sg,POS_FACEUP,REASON_EFFECT)
		end
		if sel then
			Era.Trigger(s.srcCard(e,tp),"suck_breast",sel,0,nil,tp)
		end
	else
		Duel.Damage(tp,500,REASON_EFFECT)
		local tg=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
		if #tg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=tg:Select(tp,1,1,nil)
			Duel.SendtoHand(sg,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,sg)
		end
		if sel then
			Era.Trigger(s.srcCard(e,tp),"oral",sel,0,nil,tp)
		end
	end
end
