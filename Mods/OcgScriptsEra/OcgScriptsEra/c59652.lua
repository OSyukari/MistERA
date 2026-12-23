--プリンセス・ゴブリン (Princess Goblin)
function c59652.initial_effect(c)
	c:EnableReviveLimit()
	--Always treated as a "Goblin" card even while copying a captured female's name
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	es:SetCode(EFFECT_ADD_SETCODE)
	es:SetValue(SET_GOBLIN)
	c:RegisterEffect(es)
	--Alt Xyz Summon (HOPT): send 1 Lv4 Male Goblin you control to GY + banish 1 opp GY female -> SS from Extra Deck, copy name & attach 1 material token
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_TOGRAVE+CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,59652)
	e0:SetTarget(c59652.sptg)
	e0:SetOperation(c59652.spop)
	c:RegisterEffect(e0)
	--① Your Main Phase: detach 1, add 1 Goblin monster from Deck/GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCost(c59652.thcost)
	e1:SetTarget(c59652.thtg)
	e1:SetOperation(c59652.thop)
	c:RegisterEffect(e1)
	--② Start of Battle Phase: destroy 1 opp Male monster, attach 1 Xyz Material Token
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(c59652.destg)
	e2:SetOperation(c59652.desop)
	c:RegisterEffect(e2)
	--③ Mandatory End Phase if you control a Male Goblin: attach 1 Xyz Material Token & your Goblins gain 300 ATK
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_ATKCHANGE)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(c59652.epcon)
	e3:SetOperation(c59652.epop)
	c:RegisterEffect(e3)
end
function c59652.malegob(c,tp,sc)
	return c:IsFaceup() and Era.IsGoblin(c) and Era.IsMale(c) and c:IsLevel(4)
		and c:IsAbleToGrave() and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function c59652.gyfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemove()
end
function c59652.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false)
		and Duel.IsExistingMatchingCard(c59652.malegob,tp,LOCATION_MZONE,0,1,nil,tp,c)
		and Duel.IsExistingMatchingCard(c59652.gyfem,tp,0,LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,1-tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c59652.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g1=Duel.SelectMatchingCard(tp,c59652.malegob,tp,LOCATION_MZONE,0,1,1,nil,tp,c)
	local gc=g1:GetFirst()
	if not gc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g2=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59652.gyfem),tp,0,LOCATION_GRAVE,1,1,nil)
	local fc=g2:GetFirst()
	if not fc then return end
	local fcode,fowner=Era.OriginCode(fc),Era.OriginOwner(fc)
	if Duel.SendtoGrave(gc,REASON_EFFECT)>0 and Duel.Remove(fc,POS_FACEUP,REASON_EFFECT)>0 then
		if Duel.SpecialSummon(c,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP)>0 then
			c:CompleteProcedure()
			Era.AddXyzMaterial(c,tp,1)
			Era.SetStoredCharacter(c,c,fcode,fowner)
			--G1: alt-Xyz summon notice + 全身凌辱 (JP L217-218).
			Era.Trigger(c,"summon",c,0,gc)
		end
	end
end
function c59652.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function c59652.thfilter(c)
	return Era.IsGoblin(c) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c59652.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59652.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function c59652.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59652.thfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
		Era.Trigger(e:GetHandler(),"birth",e:GetHandler())
	end
end
function c59652.destg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Era.MaleFilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,1-tp,LOCATION_MZONE)
end
function c59652.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectMatchingCard(tp,Era.MaleFilter,tp,0,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if tc and Duel.Destroy(tc,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"attach",c,0,tc)
	end
end
function c59652.malegobfield(c)
	return c:IsFaceup() and Era.IsGoblin(c) and Era.IsMale(c)
end
function c59652.epcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(c59652.malegobfield,tp,LOCATION_MZONE,0,1,nil)
end
function c59652.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	Era.AddXyzMaterial(c,tp,1)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsGoblin(tc) end,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(300)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
	end
	local doer=Era.GoblinDoer(tp,c)
	Era.Trigger(c,"boost",c,0,doer)
end
