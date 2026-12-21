--99602 時止めスイッチ（Ｔ・Ｓ・Ｐ） (Time Stop Switch (T.S.P))
local s,id=GetID()
function s.initial_effect(c)
	--① Discard 1 card, target 1 face-up female monster on the field -> freeze it (unaffected, battle indestructible, cannot attack/change pos/be material, effects negated) and generate 199602 (Release Button) into hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DISABLE+CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCost(s.cost)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,e:GetHandler()) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD,e:GetHandler())
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and Era.FemaleFilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
end
function s.tspcon(e)
	return e:GetHandler():GetFlagEffect(99602)>0
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e) and tc:IsFaceup()) then return end
	Era.GrantTouch(tc,false,s.tspcon)
	tc:RegisterFlagEffect(99602,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CLIENT_HINT,1,0,aux.Stringid(id,1))
	local codes={
		EFFECT_IMMUNE_EFFECT,EFFECT_INDESTRUCTABLE_BATTLE,EFFECT_CANNOT_ATTACK,
		EFFECT_CANNOT_CHANGE_POSITION,EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,
		EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
		EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,
		EFFECT_CANNOT_BE_RITUAL_MATERIAL,EFFECT_UNRELEASABLE_SUM,EFFECT_UNRELEASABLE_NONSUM
	}
	for _,code in ipairs(codes) do
		local ef=Effect.CreateEffect(c)
		ef:SetType(EFFECT_TYPE_SINGLE)
		ef:SetCode(code)
		ef:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		ef:SetCondition(s.tspcon)
		if code==EFFECT_IMMUNE_EFFECT then
			ef:SetValue(function(eff,re) return re:GetOwner()~=eff:GetOwner() and not re:GetHandler():IsCode(199602) end)
		else
			ef:SetValue(1)
		end
		ef:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(ef,true)
	end
	local btn=Duel.CreateToken(tp,199602)
	if btn then
		Duel.SendtoHand(btn,tp,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,btn)
	end
	Era.Trigger(c,"timestop",tc,0,c)
end
