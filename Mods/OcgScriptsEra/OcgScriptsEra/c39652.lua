--ゴブリン調教部隊 (Goblin Training Squad)
function c39652.initial_effect(c)
	--① Your Main Phase: take control of 1 opp female (ATK <= total Goblin ATK) and equip this card to it
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_CONTROL+CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,39652)
	e1:SetTarget(c39652.eqtg)
	e1:SetOperation(c39652.eqop)
	c:RegisterEffect(e1)
	--② Equipped female: taunt + cannot change battle position except by card effect
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_CANNOT_SELECT_BATTLE_TARGET)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTargetRange(0,LOCATION_MZONE)
	e2:SetCondition(c39652.tauntcon)
	e2:SetValue(c39652.tauntval)
	c:RegisterEffect(e2)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_EQUIP)
	e2b:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
	e2b:SetCondition(c39652.tauntcon)
	c:RegisterEffect(e2b)
	--③ Return this equipped card to hand: transform equipped female into a persistent slave monster & search 1 other Goblin
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1,39652+200000000)
	e3:SetCondition(c39652.trcon)
	e3:SetCost(c39652.trcost)
	e3:SetTarget(c39652.trtg)
	e3:SetOperation(c39652.trop)
	c:RegisterEffect(e3)
	--G1: End Phase reaction (JP L177-194) while on field (Monster or Equip Spell)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(c39652.reactop)
	c:RegisterEffect(e4)
end
function c39652.gobatk(tp)
	local g=Duel.GetMatchingGroup(function(c) return c:IsFaceup() and Era.IsGoblin(c) end,tp,LOCATION_MZONE,0,nil)
	return g:GetSum(Card.GetAttack)
end
function c39652.ctfilter(c,atk)
	return Era.FemaleFilter(c) and c:GetAttack()<=atk and c:IsControlerCanBeChanged()
end
function c39652.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local atk=c39652.gobatk(tp)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c39652.ctfilter,tp,0,LOCATION_MZONE,1,nil,atk) end
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,nil,1,1-tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function c39652.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local atk=c39652.gobatk(tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectMatchingCard(tp,c39652.ctfilter,tp,0,LOCATION_MZONE,1,1,nil,atk)
	local tc=g:GetFirst()
	if tc and Duel.GetControl(tc,tp) and c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		if Duel.Equip(tp,c,tc) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_EQUIP_LIMIT)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			e1:SetLabelObject(tc)
			e1:SetValue(c39652.eqlimit)
			c:RegisterEffect(e1)
			Era.Trigger(c,"train",tc)
		end
	end
end
function c39652.eqlimit(e,c)
	return c==e:GetLabelObject()
end
function c39652.tauntcon(e)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and Era.FemaleFilter(ec)
end
function c39652.tauntval(e,c)
	return c~=e:GetHandler():GetEquipTarget()
end
function c39652.trcon(e,tp,eg,ep,ev,re,r,rp)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and Era.FemaleFilter(ec)
end
function c39652.thfilter(c)
	return Era.IsGoblin(c) and c:IsType(TYPE_MONSTER) and not c:IsCode(39652) and c:IsAbleToHand()
end
function c39652.trcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if chk==0 then return c:IsAbleToHandAsCost() and ec~=nil end
	e:SetLabelObject(ec)
	Duel.SendtoHand(c,nil,REASON_COST)
end
function c39652.trtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39652.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function c39652.trop(e,tp,eg,ep,ev,re,r,rp)
	local ec=e:GetLabelObject()
	if ec and ec:IsLocation(LOCATION_MZONE) then
		Era.Trigger(e:GetHandler(),"transform",ec)
		Era.TransformToSlave(tp,ec,e)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,c39652.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
function c39652.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		Era.Trigger(c,"reaction",tc)
	end
end
