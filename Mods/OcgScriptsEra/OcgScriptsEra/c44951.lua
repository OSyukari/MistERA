--Lewd-Song Waterkin - Kitkallos (淫歌水眷-キトカロス, 44951)
function c44951.initial_effect(c)
	c:EnableReviveLimit()
	--Cannot be Fusion Summoned
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(aux.FALSE)
	c:RegisterEffect(e0)
	--Special Summon procedure: send all face-up "Waterkin Lewdgear" cards in your S/T Zone (with 5+ different names) to GY
	local e0b=Effect.CreateEffect(c)
	e0b:SetType(EFFECT_TYPE_FIELD)
	e0b:SetCode(EFFECT_SPSUMMON_PROC)
	e0b:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0b:SetRange(LOCATION_EXTRA)
	e0b:SetCondition(c44951.spcon)
	e0b:SetOperation(c44951.spop)
	c:RegisterEffect(e0b)
	--① HOPT: If Special Summoned from Extra Deck -> equip up to 5 differently-named "Waterkin Lewdgear" Spells from Deck/GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(44951,0))
	e1:SetCategory(CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,44951)
	e1:SetCondition(c44951.eqcon)
	e1:SetTarget(c44951.eqtg)
	e1:SetOperation(c44951.eqop)
	c:RegisterEffect(e1)
	--② (3+): SOPT Quick Effect -> Special Summon 1 "Waterkin" monster from GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(44951,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1)
	e2:SetCondition(c44951.revcon)
	e2:SetTarget(c44951.revtg)
	e2:SetOperation(c44951.revop)
	c:RegisterEffect(e2)
	--② (4+): Quick Effect when opponent activates monster effect or Spell/Trap -> send 1 equipped "Waterkin Lewdgear" Spell to GY; negate & destroy
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(44951,2))
	e3:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_CHAINING)
	e3:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(c44951.negcon)
	e3:SetCost(c44951.negcost)
	e3:SetTarget(c44951.negtg)
	e3:SetOperation(c44951.negop)
	c:RegisterEffect(e3)
	--② (5+): Continuous -> opponent cannot activate Spell/Trap cards or effects
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e4:SetCode(EFFECT_CANNOT_ACTIVATE)
	e4:SetRange(LOCATION_MZONE)
	e4:SetTargetRange(0,1)
	e4:SetCondition(c44951.lockcon)
	e4:SetValue(c44951.lockval)
	c:RegisterEffect(e4)
end
function c44951.chlimit(e,ep,tp)
	return tp==ep
end
function c44951.stfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsAbleToGraveAsCost()
end
function c44951.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	if Duel.GetLocationCountFromEx(tp,tp,nil,c)<=0 then return false end
	local g=Duel.GetMatchingGroup(c44951.stfilter,tp,LOCATION_SZONE,0,nil)
	return g:GetClassCount(Card.GetCode)>=5
end
function c44951.spop(e,tp,eg,ep,ev,re,r,rp,c)
	local g=Duel.GetMatchingGroup(c44951.stfilter,tp,LOCATION_SZONE,0,nil)
	Duel.SendtoGrave(g,REASON_COST)
end
function c44951.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonLocation(LOCATION_EXTRA)
end
function c44951.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(Era.WaterKinEquipFilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
	Duel.SetChainLimit(c44951.chlimit)
end
function c44951.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	local sz=Duel.GetLocationCount(tp,LOCATION_SZONE)
	local ft=math.min(5,sz)
	if ft<=0 then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(Era.WaterKinEquipFilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,1,math.min(ft,g:GetClassCount(Card.GetCode)))
	if not sg then return end
	for ec in aux.Next(sg) do
		if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then break end
		Era.WaterKinEquip(tp,c,ec,false)
	end
end
function c44951.revcon(e,tp,eg,ep,ev,re,r,rp)
	return Era.WaterKinCountEquipped(e:GetHandler())>=3
end
function c44951.revfilter(c,e,tp)
	return c:IsSetCard(SET_WATERKIN) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c44951.revtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c44951.revfilter,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
	Duel.SetChainLimit(c44951.chlimit)
end
function c44951.revop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c44951.revfilter),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c44951.negcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and not e:GetHandler():IsStatus(STATUS_BATTLE_DESTROYED)
		and Duel.IsChainNegatable(ev)
		and (re:IsActiveType(TYPE_MONSTER) or re:IsHasType(EFFECT_TYPE_ACTIVATE))
		and Era.WaterKinCountEquipped(e:GetHandler())>=4
end
function c44951.negcostfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsType(TYPE_SPELL) and c:IsAbleToGraveAsCost()
end
function c44951.negcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local eqg=e:GetHandler():GetEquipGroup():Filter(c44951.negcostfilter,nil)
	if chk==0 then return #eqg>0 end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local sg=eqg:Select(tp,1,1,nil)
	Duel.SendtoGrave(sg,REASON_COST)
end
function c44951.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
	Duel.SetChainLimit(c44951.chlimit)
end
function c44951.negop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then
		Duel.Destroy(eg,REASON_EFFECT)
	end
end
function c44951.lockcon(e)
	return Era.WaterKinCountEquipped(e:GetHandler())>=5
end
function c44951.lockval(e,re,tp)
	return re:IsActiveType(TYPE_SPELL+TYPE_TRAP)
end
