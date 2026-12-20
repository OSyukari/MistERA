--Lewd-Song Waterkin - Havnis (淫歌水眷-ハゥフニス, 45952)
function c45952.initial_effect(c)
	c:EnableReviveLimit()
	--Link Summon: 2 DARK monsters, including a "Waterkin" monster
	aux.AddLinkProcedure(c,aux.FilterBoolFunction(Card.IsLinkAttribute,ATTRIBUTE_DARK),2,2,c45952.lcheck)
	--① HOPT: If Link Summoned -> equip up to 2 "Waterkin Lewdgear" Spells from GY, then can destroy 1 opponent card
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(45952,0))
	e1:SetCategory(CATEGORY_EQUIP+CATEGORY_DESTROY)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,45952)
	e1:SetCondition(c45952.eqcon)
	e1:SetTarget(c45952.eqtg)
	e1:SetOperation(c45952.eqop)
	c:RegisterEffect(e1)
	--② HOPT: Main Phase -> send 1 equipped "Waterkin Lewdgear" Spell to GY; add 1 "Waterkin Lewdgear" Spell from Deck/GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(45952,1))
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,45952+100000)
	e2:SetCost(c45952.eqcost)
	e2:SetTarget(c45952.thtg)
	e2:SetOperation(c45952.thop)
	c:RegisterEffect(e2)
	--③ HOPT: Main Phase -> send 1 equipped "Waterkin Lewdgear" Spell to GY; SS 1 "Joy-Song Waterkin" from Deck
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(45952,2))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,45952+200000)
	e3:SetCost(c45952.eqcost)
	e3:SetTarget(c45952.sptg)
	e3:SetOperation(c45952.spop)
	c:RegisterEffect(e3)
end
function c45952.lcheck(g,lc)
	return g:IsExists(Card.IsLinkSetCard,1,nil,SET_WATERKIN)
end
function c45952.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK)
end
function c45952.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local canEq=Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(Era.WaterKinEquipFilter,tp,LOCATION_GRAVE,0,1,nil)
		local canDes=Duel.IsExistingMatchingCard(aux.TRUE,tp,0,LOCATION_ONFIELD,1,nil)
		return canEq or canDes
	end
end
function c45952.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		local sz=Duel.GetLocationCount(tp,LOCATION_SZONE)
		local ft=math.min(2,sz)
		if ft>0 and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(Era.WaterKinEquipFilter),tp,LOCATION_GRAVE,0,1,nil) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
			local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Era.WaterKinEquipFilter),tp,LOCATION_GRAVE,0,1,ft,nil)
			for ec in aux.Next(g) do
				if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then break end
				Era.WaterKinEquip(tp,c,ec,false)
			end
		end
	end
	local dg=Duel.GetMatchingGroup(aux.TRUE,tp,0,LOCATION_ONFIELD,nil)
	if #dg>0 and Duel.SelectYesNo(tp,aux.Stringid(45952,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local sg=dg:Select(tp,1,1,nil)
		Duel.HintSelection(sg)
		Duel.Destroy(sg,REASON_EFFECT)
	end
end
function c45952.eqcostfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsType(TYPE_SPELL) and c:IsAbleToGraveAsCost()
end
function c45952.eqcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local eqg=e:GetHandler():GetEquipGroup():Filter(c45952.eqcostfilter,nil)
	if chk==0 then return #eqg>0 end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local sg=eqg:Select(tp,1,1,nil)
	Duel.SendtoGrave(sg,REASON_COST)
end
function c45952.thfilter(c)
	return c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsType(TYPE_SPELL) and c:IsAbleToHand()
end
function c45952.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c45952.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function c45952.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c45952.thfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
function c45952.spfilter(c,e,tp)
	return c:IsSetCard(SET_JOY_SONG_WATERKIN) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c45952.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c45952.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function c45952.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c45952.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
