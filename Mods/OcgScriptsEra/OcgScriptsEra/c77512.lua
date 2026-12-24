--惑乱魔の幕上の愛巣 / Wakuranma Curtained Love Nest
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_DEFCHANGE+CATEGORY_DISABLE+CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.wakfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return false end
	local g=Duel.GetMatchingGroup(s.wakfilter,tp,LOCATION_MZONE,0,nil)
	if chk==0 then return #g>0 and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,1,g:GetClassCount(Card.GetCode))
	Duel.SetTargetCard(sg)
	Duel.SetChainLimit(function(re,rp,tp2) return rp==tp2 end)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tg=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(Card.IsRelateToEffect,nil,e):Filter(Card.IsFaceup,nil)
	if #tg==0 then return end
	local og=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
	local totalDef=0
	for wc in aux.Next(tg) do
		for oc in aux.Next(og) do
			Era.Wakuranma.AddFromCard(oc,wc)
		end
		if wc:IsDefenseAbove(0) then
			local d=wc:GetDefense()
			if wc:IsDefensePos() then d=math.floor(d/2) end
			totalDef=totalDef+d
			local ed=Effect.CreateEffect(c)
			ed:SetType(EFFECT_TYPE_SINGLE)
			ed:SetCode(EFFECT_SET_DEFENSE_FINAL)
			ed:SetValue(0)
			ed:SetReset(RESET_EVENT+RESETS_STANDARD)
			wc:RegisterEffect(ed)
		end
	end
	--Check if any opponent Male/Futanari monster has ATK > totalDef (leftmost by sequence)
	local conqueror=nil
	for oc in aux.Next(og) do
		if Era.HasPenis(oc) and oc:GetAttack()>totalDef then
			if not conqueror or oc:GetSequence()<conqueror:GetSequence() then
				conqueror=oc
			end
		end
	end
	if conqueror then
		for wc in aux.Next(tg) do
			Era.Wakuranma.EquipMeatArmor(wc,conqueror,1-tp)
		end
		return
	end
	for oc in aux.Next(og) do
		if totalDef>0 then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_UPDATE_ATTACK)
			e1:SetValue(-totalDef)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			oc:RegisterEffect(e1)
		end
		if oc:GetAttack()==0 then
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			oc:RegisterEffect(e2)
			local e3=e2:Clone()
			e3:SetCode(EFFECT_DISABLE_EFFECT)
			oc:RegisterEffect(e3)
		end
	end
end
