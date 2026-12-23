--ディアベルズ・アス・ゴブリンライダーズ (Diabell's Ass Goblin Riders)
function c59655.initial_effect(c)
	c:EnableReviveLimit()
	--Always treated as a "Goblin Rider" ("Goblin") card even while copying a captured Diabell's name
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	es:SetCode(EFFECT_ADD_SETCODE)
	es:SetValue(SET_GOBLIN_RIDER)
	c:RegisterEffect(es)
	--Standard Xyz Summon: 2 Level 7 monsters
	aux.AddXyzProcedure(c,nil,7,2)
	--Alt Xyz Summon (HOPT): send 1 non-Goblin Diabell monster from either field to GY -> Xyz Summon this, attach 1 token & copy name
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,59655)
	e0:SetTarget(c59655.sptg)
	e0:SetOperation(c59655.spop)
	c:RegisterEffect(e0)
	--① Quick (HOPT): when a female monster activates an effect, target 1 face-up opp monster; send it to GY and attach 1 Xyz Material Token
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_CHAINING)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,59655+100)
	e1:SetCondition(c59655.tgcon)
	e1:SetTarget(c59655.tgtg)
	e1:SetOperation(c59655.tgop)
	c:RegisterEffect(e1)
	--② Either End Phase (HOPT): send 1 Sinful Spoils Spell/Trap from Deck to GY and attach 1 Xyz Material Token
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,59655+200)
	e2:SetTarget(c59655.eptg)
	e2:SetOperation(c59655.epop)
	c:RegisterEffect(e2)
	--G1: End Phase reaction (JP L297-307 / BAD_ASS_EROTEXT 2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetOperation(c59655.reactop)
	c:RegisterEffect(e3)
end
function c59655.ovfilter(c,tp,sc)
	return c:IsFaceup() and c:IsSetCard(SET_DIABELL) and not Era.IsGoblin(c)
		and c:IsAbleToGrave() and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function c59655.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false)
		and Duel.IsExistingMatchingCard(c59655.ovfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp,c) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,PLAYER_ALL,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c59655.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c59655.ovfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,tp,c)
	local tc=g:GetFirst()
	if not tc then return end
	local fcode,fowner=Era.OriginCode(tc),Era.OriginOwner(tc)
	if Duel.SendtoGrave(tc,REASON_EFFECT)>0 and Duel.SpecialSummon(c,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP)>0 then
		c:CompleteProcedure()
		Era.AddXyzMaterial(c,tp,1)
		Era.SetStoredCharacter(c,c,fcode,fowner)
		--G1: alt-Xyz summon (JP L195 / BAD_ASS_EROTEXT 0)
		Era.Trigger(c,"summon",c)
	end
end
function c59655.tgcon(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	return re:IsActiveType(TYPE_MONSTER) and rc and Era.IsFemale(rc)
end
function c59655.tgfilter(c)
	return c:IsFaceup() and c:IsAbleToGrave()
end
function c59655.tgtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and c59655.tgfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(c59655.tgfilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectTarget(tp,c59655.tgfilter,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,g,1,0,0)
end
function c59655.tgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		--G1: JP ERB Effect 1 (L199-206) has no EROTIC_MOVE; non-ERB trigger trimmed.
	end
end
function c59655.ssfilter(c)
	return c:IsSetCard(SET_SINFUL_SPOILS) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToGrave()
end
function c59655.eptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59655.ssfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function c59655.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c59655.ssfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"attach",c,1,Era.GoblinDoer(tp,c))
	end
end
function c59655.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"reaction",c)
end
